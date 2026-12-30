using Nesto.Infrastructure.Shared;
using CommunityToolkit.Mvvm.ComponentModel;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Linq;
using System.ComponentModel;

namespace Nesto.Modulos.PedidoCompra.Models
{
    public class PedidoCompraWrapper : ObservableObject
    {
        public PedidoCompraWrapper(PedidoCompraDTO pedido, IPedidoCompraService servicio)
        {
            if (pedido == null)
            {
                return;
            }
            Model = pedido;
            UltimaFechaRecepcion = pedido.Fecha;
            UltimoTipoLinea = Constantes.LineasPedido.TiposLinea.PRODUCTO;
            Lineas = new ObservableCollection<LineaPedidoCompraWrapper>();
            Lineas.CollectionChanged += ContentCollectionChanged;
            foreach (var linea in Model.Lineas)
            {
                var lineaNueva = new LineaPedidoCompraWrapper(linea as LineaPedidoCompraDTO, servicio);
                lineaNueva.Pedido = this;
                Lineas.Add(lineaNueva);
            }
        }

        private void ContentCollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.NewItems != null)
            {
                foreach (LineaPedidoCompraWrapper item in e.NewItems)
                {
                    if (item != null)
                    {
                        item.PropertyChanged += LineaOnPropertyChanged;
                        if (item.Id == 0)
                        {
                            item.TipoLinea = UltimoTipoLinea;
                            item.FechaRecepcion = UltimaFechaRecepcion;
                            item.Pedido = this;
                            int posicion = Lineas.IndexOf(item);
                            ((List<LineaPedidoCompraDTO>)Model.Lineas).Insert(posicion, item.Model);
                        }
                        else
                        {
                            UltimoTipoLinea = item.TipoLinea;
                            UltimaFechaRecepcion = item.FechaRecepcion;
                        }
                    }
                }
            }

            if (e.OldItems != null)
            {
                foreach (LineaPedidoCompraWrapper item in e.OldItems)
                {
                    if (item != null)
                    {
                        item.PropertyChanged -= LineaOnPropertyChanged;
                        Model.Lineas.Remove(item.Model);
                    }
                }
                OnPropertyChanged(string.Empty);
            }
        }

        private void LineaOnPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            // Vacío = ha cambiado la línea entera (al cargar un producto)
            bool todo = string.IsNullOrEmpty(e.PropertyName);
            if (todo || e.PropertyName == nameof(BaseImponible))
            {
                OnPropertyChanged(nameof(BaseImponible));
            }
            if (todo || e.PropertyName == nameof(Total))
            {
                OnPropertyChanged(nameof(Total));
                OnPropertyChanged(nameof(ImporteIrpf));
                OnPropertyChanged(nameof(TieneIrpf));
                OnPropertyChanged(nameof(TextoIrpf));
                OnPropertyChanged(nameof(ImportesPorTipoIva));
            }
        }

        public PedidoCompraDTO Model { get; set; }

        public int Id
        {
            get => Model != null ? Model.Id : 0;
            set
            {
                Model.Id = value;
                OnPropertyChanged(nameof(Id));
            }
        }

        // ---------- Nesto#662: la cabecera que se ve y se cambia (mientras no esté facturado) ----------

        /// <summary>El número de documento del proveedor (NºDocumentoProv; en el DTO, FacturaProveedor). Como mucho 20 caracteres.</summary>
        public string FacturaProveedor
        {
            get => Model?.FacturaProveedor;
            set => CambiarCabecera(Model?.FacturaProveedor, value, v => Model.FacturaProveedor = v);
        }

        public DateTime? Fecha
        {
            get => Model == null || Model.Fecha == DateTime.MinValue ? null : Model.Fecha;
            set => CambiarCabecera(Fecha, value, v => Model.Fecha = v?.Date ?? DateTime.MinValue);
        }

        public string FormaPago
        {
            get => Model?.FormaPago;
            set => CambiarCabecera(Model?.FormaPago?.Trim(), value?.Trim(), v => Model.FormaPago = v);
        }

        public string PlazosPago
        {
            // Incidencia 1764: sin el relleno de la columna char («1/30      » en los pedidos sin crear): el selector lo compara tal cual con
            // su lista, que viene sin él, y decía «ya no está permitido para este cliente» en todos, con el desplegable vacío.
            get => Model?.PlazosPago?.Trim();
            set => CambiarCabecera(Model?.PlazosPago?.Trim(), value?.Trim(), v => Model.PlazosPago = v);
        }

        public DateTime? PrimerVencimiento
        {
            get => Model == null || Model.PrimerVencimiento == DateTime.MinValue ? null : Model.PrimerVencimiento;
            set => CambiarCabecera(PrimerVencimiento, value, v => Model.PrimerVencimiento = v?.Date ?? DateTime.MinValue);
        }

        public string Comentarios
        {
            get => Model?.Comentarios;
            set => CambiarCabecera(Model?.Comentarios, value, v => Model.Comentarios = v);
        }

        /// <summary>Alguna línea ya está facturada: la cabecera ya no se cambia.</summary>
        public bool EstaFacturado => TextosGuardarPedidoCompra.EstaFacturado(Model);
        public bool CabeceraEditable => Model != null && !EstaFacturado;
        public string MotivoCabeceraNoEditable => EstaFacturado ? TextosGuardarPedidoCompra.CABECERA_FACTURADA : null;
        /// <summary>Hay líneas con albarán o factura (en gris): se explica encima de la rejilla.</summary>
        public bool HayLineasNoModificables => Model?.Lineas != null && Model.Lineas.Any(l => l != null && TextosGuardarPedidoCompra.MotivoLineaNoModificable(l.Estado) != null);

        private void CambiarCabecera<T>(T actual, T nuevo, Action<T> poner, [System.Runtime.CompilerServices.CallerMemberName] string propiedad = null)
        {
            if (Model == null || EqualityComparer<T>.Default.Equals(actual, nuevo))
            {
                return;
            }
            poner(nuevo);
            OnPropertyChanged(propiedad);
        }

        // ---------- Nesto#663: la cuenta, el IVA y la imputación de cada línea ----------

        private List<OpcionCompra> _tiposIva;
        /// <summary>El IVA en una lista con su porcentaje (los del proveedor, más los que ya lleven las líneas).</summary>
        public List<OpcionCompra> TiposIva => _tiposIva ??= ReglaImputacionCompra.TiposIva(Model?.ParametrosIva, Model?.Lineas?.Where(l => l != null).Select(l => l.CodigoIvaProducto));

        /// <summary>El total de cada tipo de IVA, como los agrupa la factura.</summary>
        public List<ImporteTipoIvaCompra> ImportesPorTipoIva => ReglaIvaPorTipoCompra.PorTipo(Model?.Lineas).Where(t => t.BaseImponible != 0).ToList();

        /// <summary>Lo que hay que hacer cuando en una línea se elige una cuenta que existe (completarla con la última factura del proveedor).</summary>
        internal Func<LineaPedidoCompraWrapper, System.Threading.Tasks.Task> AlElegirCuenta { get; set; }
        /// <summary>Nesto#669: antes de poner en una línea los códigos de una tabla (para que ya estén en los desplegables, que si no los borrarían).</summary>
        internal Action<ControlesUsuario.Models.ResultadoCodigoMaestro> AntesDePonerCodigos { get; set; }

        public decimal BaseImponible => Model != null ? Model.BaseImponible : 0;
        public decimal Total => Model != null ? Model.Total : 0;
        /// <summary>17/12/26: «IRPF −393,75 €; a pagar 2.231,25 €» junto al total, solo si el pedido lleva IRPF.</summary>
        public decimal ImporteIrpf => Model != null ? Model.ImporteIrpf : 0;
        public bool TieneIrpf => ImporteIrpf != 0;
        public string TextoIrpf => TieneIrpf ? TextosFacturaCompra.TextoIrpf(ImporteIrpf, Total) : string.Empty;
        /// <summary>NestoAPI#510: pronto pago del plazo (tanto por uno). Lo fija el servidor al leer y al crear.</summary>
        public decimal DescuentoPP => Model != null ? Model.DescuentoPP : 0;
        public bool TieneDescuentoPP => DescuentoPP > 0;
        internal int EstadoDefecto = 1;
        internal string UltimoTipoLinea;
        internal DateTime UltimaFechaRecepcion;

        private ObservableCollection<LineaPedidoCompraWrapper> _lineas;
        public ObservableCollection<LineaPedidoCompraWrapper> Lineas
        {
            get => _lineas;
            set
            {
                foreach (var detail in value)
                {
                    detail.Pedido = this;
                }
                SetProperty(ref _lineas, value); 
            }
        }
    }
}

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ControlesUsuario.Models;
using ControlesUsuario.Services;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Modulos.PedidoCompra.Models;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;

namespace Nesto.Modulos.PedidoCompra.ViewModels
{
    /// <summary>
    /// Nesto#663 (épica Nesto#660): el recuadro de debajo de la rejilla con la delegación, la forma de venta, el departamento y el centro de
    /// coste de la línea de cuenta elegida, y la propuesta de la última factura del proveedor. La propuesta se lee UNA vez por proveedor y
    /// solo cuando hace falta (al elegir una cuenta o pulsar el botón), no al abrir el pedido.
    /// </summary>
    public class ImputacionLineasCompraViewModel : ObservableObject
    {
        private readonly IPedidoCompraService _servicio;
        private readonly IServicioDialogos _dialogos;
        private readonly IServicioCodigosMaestros _codigos;
        private PedidoCompraWrapper _pedido;
        private string _claveFacturas;
        private Task<FacturasAnterioresCompra> _facturas;
        private string _empresaFormasVenta;
        private CatalogoCodigosMaestros _ofrecidos;

        public ImputacionLineasCompraViewModel(IPedidoCompraService servicio, IServicioDialogos dialogos, IServicioCodigosMaestros codigos = null)
        {
            _servicio = servicio;
            _dialogos = dialogos;
            _codigos = codigos;
            foreach (Sede sede in Constantes.Sedes.ListaSedes)
            {
                Delegaciones.Add(new OpcionCompra(sede.Codigo, $"{sede.Codigo} - {sede.Nombre}"));
            }
            Anadir(Departamentos, Constantes.Empresas.DEPARTAMENTO_DEFECTO);
            Anadir(CentrosCoste, Constantes.Empresas.CENTRO_COSTE_DEFECTO);
            UsarPropuestaCommand = new AsyncRelayCommand(UsarPropuestaAsync, () => Linea != null && Linea.EsDeCuenta && Linea.EsModificable);
        }

        // Las listas solo crecen: quitar de una lista el código elegido lo borraría de la línea
        public ObservableCollection<OpcionCompra> Delegaciones { get; } = new();
        public ObservableCollection<OpcionCompra> FormasVenta { get; } = new();
        /// <summary>No hay ninguna lista de departamentos en la API: se ofrecen los que ya se usan con este proveedor y se puede escribir otro.</summary>
        public ObservableCollection<string> Departamentos { get; } = new();
        /// <summary>Como los departamentos.</summary>
        public ObservableCollection<string> CentrosCoste { get; } = new();

        private LineaPedidoCompraWrapper _linea;
        /// <summary>La línea elegida en la rejilla.</summary>
        public LineaPedidoCompraWrapper Linea
        {
            get => _linea;
            set
            {
                if (ReferenceEquals(_linea, value))
                {
                    return;
                }
                if (_linea != null)
                {
                    _linea.PropertyChanged -= LineaPropertyChanged;
                }
                // Antes de enseñarla: sus códigos tienen que estar en las listas
                OfrecerCodigosDe(value);
                _linea = value;
                if (_linea != null)
                {
                    _linea.PropertyChanged += LineaPropertyChanged;
                }
                OnPropertyChanged(nameof(Linea));
                AlCambiarLinea();
            }
        }

        /// <summary>El recuadro solo sale con una línea de cuenta (o de inmovilizado) elegida.</summary>
        public bool Visible => Linea != null && Linea.EsDeCuenta;

        private string _mensajePropuesta;
        /// <summary>De qué factura sale la propuesta y si las anteriores no coinciden, o por qué no hay.</summary>
        public string MensajePropuesta
        {
            get => _mensajePropuesta;
            private set => SetProperty(ref _mensajePropuesta, value);
        }

        public AsyncRelayCommand UsarPropuestaCommand { get; }

        /// <summary>La última lectura lanzada sola (para esperarla en las pruebas).</summary>
        internal Task UltimaCarga { get; private set; } = Task.CompletedTask;

        private void LineaPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(LineaPedidoCompraWrapper.EsDeCuenta) || e.PropertyName == nameof(LineaPedidoCompraWrapper.EsModificable))
            {
                AlCambiarLinea();
            }
        }

        private void AlCambiarLinea()
        {
            OnPropertyChanged(nameof(Visible));
            UsarPropuestaCommand.NotifyCanExecuteChanged();
            if (Visible)
            {
                UltimaCarga = CargarFormasVenta();
                _ = CargarCodigos();
            }
        }

        /// <summary>El pedido que se enseña: se comprueban sus cuentas (las de las líneas que aún se pueden cambiar) sin tocar nada.</summary>
        internal void EstablecerPedido(PedidoCompraWrapper pedido)
        {
            if (_pedido != null)
            {
                _pedido.AlElegirCuenta = null;
                _pedido.AntesDePonerCodigos = null;
            }
            _pedido = pedido?.Model == null ? null : pedido;
            Linea = null;
            string clave = _pedido == null ? null : $"{_pedido.Model.Empresa?.Trim()}|{_pedido.Model.Proveedor?.Trim()}";
            if (clave != _claveFacturas)
            {
                _claveFacturas = clave;
                _facturas = null;
                MensajePropuesta = null;
            }
            if (_pedido == null)
            {
                return;
            }
            _pedido.AlElegirCuenta = CompletarConLaUltimaFactura;
            _pedido.AntesDePonerCodigos = Ofrecer;
            UltimaCarga = ComprobarCuentas(_pedido);
        }

        private async Task ComprobarCuentas(PedidoCompraWrapper pedido)
        {
            foreach (LineaPedidoCompraWrapper linea in pedido.Lineas.Where(l => l != null && l.EsDeCuenta && l.EsModificable).ToList())
            {
                if (!ReferenceEquals(pedido, _pedido))
                {
                    return;
                }
                _ = await linea.ComprobarCuenta();
            }
        }

        private async Task CargarFormasVenta()
        {
            string empresa = _pedido?.Model?.Empresa?.Trim();
            if (string.IsNullOrEmpty(empresa) || empresa == _empresaFormasVenta || _servicio == null)
            {
                return;
            }
            _empresaFormasVenta = empresa;
            try
            {
                foreach (FormaVentaItem forma in (await _servicio.CargarFormasVenta(empresa) ?? new List<FormaVentaItem>()).Where(f => !string.IsNullOrWhiteSpace(f?.Numero)))
                {
                    Anadir(FormasVenta, forma.Numero.Trim(), forma.TextoFormateado);
                }
            }
            catch (Exception)
            {
                _empresaFormasVenta = null; // se vuelve a intentar con la siguiente línea; mientras, los códigos que ya se conocen
            }
        }

        /// <summary>
        /// Nesto#669: los códigos de las casillas enlazadas, en una llamada (la primera vez) y sin esperarlos. Los que no están anulados se
        /// ofrecen en las listas: en las cerradas solo se puede teclear lo que tienen.
        /// </summary>
        private async Task CargarCodigos()
        {
            string empresa = _pedido?.Model?.Empresa?.Trim();
            if (_codigos == null || string.IsNullOrEmpty(empresa))
            {
                return;
            }
            CatalogoCodigosMaestros catalogo = await _codigos.CargarAsync(empresa, CamposMaestros.Imputacion);
            if (catalogo == null || ReferenceEquals(catalogo, _ofrecidos) || empresa != _pedido?.Model?.Empresa?.Trim())
            {
                return;
            }
            _ofrecidos = catalogo;
            IEnumerable<CodigoMaestro> Vivos(string campo) => catalogo.Codigos(campo).Where(c => !c.Anulado);
            string Texto(CodigoMaestro c) => string.IsNullOrWhiteSpace(c.Descripcion) ? null : $"{c.Codigo.Trim()} - {c.Descripcion.Trim()}";
            foreach (CodigoMaestro c in Vivos(CamposMaestros.DELEGACION))
            {
                Anadir(Delegaciones, c.Codigo.Trim(), Texto(c));
            }
            foreach (CodigoMaestro c in Vivos(CamposMaestros.FORMA_VENTA))
            {
                Anadir(FormasVenta, c.Codigo.Trim(), Texto(c));
            }
            foreach (CodigoMaestro c in Vivos(CamposMaestros.DEPARTAMENTO))
            {
                Anadir(Departamentos, c.Codigo.Trim());
            }
            foreach (CodigoMaestro c in Vivos(CamposMaestros.CENTRO_COSTE))
            {
                Anadir(CentrosCoste, c.Codigo.Trim());
            }
        }

        /// <summary>Al elegir una cuenta: rellena lo que esté vacío. Si no se puede leer la última factura, se dice en el recuadro y ya está.</summary>
        private async Task CompletarConLaUltimaFactura(LineaPedidoCompraWrapper linea)
        {
            string clave = _claveFacturas;
            string cuenta = linea.Producto;
            PropuestaFacturaCompra propuesta;
            try
            {
                propuesta = await LeerPropuesta();
            }
            catch (Exception ex)
            {
                if (clave == _claveFacturas)
                {
                    MensajePropuesta = ex.Message;
                }
                return;
            }
            // Mientras se leía se puede haber cargado otro pedido o cambiado la cuenta
            if (clave != _claveFacturas || linea.Producto != cuenta)
            {
                return;
            }
            Aplicar(linea, ReglaImputacionCompra.Para(propuesta, cuenta), sobrescribir: false);
        }

        /// <summary>El botón: pone en la línea lo de la última factura aunque ya tuviera otra cosa.</summary>
        internal async Task UsarPropuestaAsync()
        {
            LineaPedidoCompraWrapper linea = Linea;
            if (linea == null || !linea.EsDeCuenta || !linea.EsModificable)
            {
                return;
            }
            string clave = _claveFacturas;
            PropuestaFacturaCompra propuesta;
            try
            {
                propuesta = await LeerPropuesta();
            }
            catch (Exception ex)
            {
                _dialogos.ShowError(ex.Message);
                return;
            }
            if (clave != _claveFacturas)
            {
                return;
            }
            LineaPropuestaCompra datos = ReglaImputacionCompra.Para(propuesta, linea.Producto);
            if (datos == null)
            {
                _dialogos.ShowError(TextosImputacionCompra.MotivoSinPropuesta(propuesta, linea.Producto));
                return;
            }
            if (string.IsNullOrWhiteSpace(linea.Producto))
            {
                linea.Producto = datos.Cuenta;
                await linea.UltimaCarga;
            }
            Aplicar(linea, datos, sobrescribir: true);
        }

        private void Aplicar(LineaPedidoCompraWrapper linea, LineaPropuestaCompra datos, bool sobrescribir)
        {
            if (datos == null)
            {
                return;
            }
            Ofrecer(datos);
            linea.AplicarPropuesta(datos, sobrescribir);
        }

        private async Task<PropuestaFacturaCompra> LeerPropuesta() => (await LeerFacturasAnteriores())?.Propuesta;

        /// <summary>Las facturas anteriores del proveedor del pedido (se leen una vez y sus códigos se ofrecen en las listas). Lanza si no se pueden leer.</summary>
        internal async Task<FacturasAnterioresCompra> LeerFacturasAnteriores()
        {
            if (_pedido == null || _servicio == null)
            {
                return null;
            }
            string clave = _claveFacturas;
            Task<FacturasAnterioresCompra> lectura = _facturas ??= _servicio.LeerFacturasAnteriores(_pedido.Model.Empresa, _pedido.Model.Proveedor);
            FacturasAnterioresCompra facturas;
            try
            {
                facturas = await lectura;
            }
            catch
            {
                if (ReferenceEquals(_facturas, lectura))
                {
                    _facturas = null; // para poder volver a intentarlo
                }
                throw;
            }
            if (clave == _claveFacturas)
            {
                foreach (LineaPropuestaCompra l in facturas?.Facturas?.Where(f => f?.Lineas != null).SelectMany(f => f.Lineas).Where(l => l != null) ?? Enumerable.Empty<LineaPropuestaCompra>())
                {
                    Ofrecer(l);
                }
                MensajePropuesta = TextosImputacionCompra.Propuesta(facturas?.Propuesta);
            }
            return facturas;
        }

        private void OfrecerCodigosDe(LineaPedidoCompraWrapper linea)
        {
            if (linea?.Model == null)
            {
                return;
            }
            Ofrecer(new LineaPropuestaCompra { Delegacion = linea.Delegacion, FormaVenta = linea.FormaVenta, Departamento = linea.Departamento, CentroCoste = linea.CentroCoste });
        }

        /// <summary>El código de la tabla y los que rellena.</summary>
        private void Ofrecer(ResultadoCodigoMaestro resultado)
        {
            string De(string campo) => resultado.Encontrado && resultado.Campo == campo ? resultado.Codigo : resultado.Rellena.TryGetValue(campo, out string codigo) ? codigo : null;
            Ofrecer(new LineaPropuestaCompra
            {
                Delegacion = De(CamposMaestros.DELEGACION), FormaVenta = De(CamposMaestros.FORMA_VENTA), Departamento = De(CamposMaestros.DEPARTAMENTO), CentroCoste = De(CamposMaestros.CENTRO_COSTE)
            });
        }

        private void Ofrecer(LineaPropuestaCompra datos)
        {
            Anadir(Delegaciones, ReglaImputacionCompra.Codigo(datos.Delegacion), null);
            Anadir(FormasVenta, ReglaImputacionCompra.Codigo(datos.FormaVenta), null);
            Anadir(Departamentos, ReglaImputacionCompra.Codigo(datos.Departamento));
            Anadir(CentrosCoste, ReglaImputacionCompra.Codigo(datos.CentroCoste));
        }

        private static void Anadir(ObservableCollection<OpcionCompra> lista, string codigo, string texto)
        {
            if (codigo == null)
            {
                return;
            }
            OpcionCompra existente = lista.FirstOrDefault(o => o.Codigo == codigo);
            if (existente == null)
            {
                lista.Add(new OpcionCompra(codigo, texto ?? codigo));
            }
            else if (texto != null)
            {
                existente.Texto = texto;
            }
        }

        private static void Anadir(ObservableCollection<string> lista, string codigo)
        {
            if (codigo != null && !lista.Contains(codigo))
            {
                lista.Add(codigo);
            }
        }
    }
}

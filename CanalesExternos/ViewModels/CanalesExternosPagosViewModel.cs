using Microsoft.VisualBasic;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Modulos.Cajas.Interfaces;
using Nesto.Modulos.Cajas.Models;
using Nesto.Modulos.CanalesExternos.Interfaces;
using Nesto.Modulos.CanalesExternos.Models;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;

namespace Nesto.Modulos.CanalesExternos.ViewModels
{
    public class CanalesExternosPagosViewModel : ObservableObject
    {
        private const string BANCO_AMAZON = "57200013";
        private const string CUENTA_COMISIONES = "62300023";
        // Las de diferencias de cambio, en un solo sitio: ReglaDiferenciaCambioAmazon (Carlos 03/12/26)
        private const string CUENTA_DIFERENCIA_NEGATIVA_CAMBIO = ReglaDiferenciaCambioAmazon.CUENTA_DIFERENCIA_NEGATIVA_CAMBIO;
        private const string CUENTA_DIFERENCIA_POSITIVA_CAMBIO = ReglaDiferenciaCambioAmazon.CUENTA_DIFERENCIA_POSITIVA_CAMBIO;

        private IServicioDialogos dialogService { get; }

        private readonly ICanalesExternosPagosService _servicio;
        private readonly IContabilidadService _contabilidadService;

        public CanalesExternosPagosViewModel(IServicioDialogos dialogService, ICanalesExternosPagosService canalesExternosPagosService, IContabilidadService contabilidadService)
        {
            Titulo = "Canales Externos Pagos";
            this.dialogService = dialogService;
            _servicio = canalesExternosPagosService;
            _contabilidadService = contabilidadService;

            CargarPagosCommand = new RelayCommand(OnCargarPagos);
            CargarDetallePagoCommand = new RelayCommand(OnCargarDetallePago);
            ContabilizarPagoCommand = new RelayCommand(OnContabilizarPago, CanContabilizarPago);
        }

        private bool _estaOcupado;
        public bool EstaOcupado
        {
            get => _estaOcupado; set => SetProperty(ref _estaOcupado, value);
        }

        private DateTime _fechaDesde = DateTime.Today.AddMonths(-2);
        public DateTime FechaDesde
        {
            get => _fechaDesde; set => SetProperty(ref _fechaDesde, value);
        }

        private ObservableCollection<PagoCanalExterno> _listaPagos;
        public ObservableCollection<PagoCanalExterno> ListaPagos
        {
            get => _listaPagos; set => SetProperty(ref _listaPagos, value);
        }

        private int _numeroMaxGruposEventos = 40;
        public int NumeroMaxGruposEventos
        {
            get => _numeroMaxGruposEventos; set => SetProperty(ref _numeroMaxGruposEventos, value);
        }

        private PagoCanalExterno _pagoSeleccionado;
        public PagoCanalExterno PagoSeleccionado
        {
            get => _pagoSeleccionado;
            set
            {
                _ = SetProperty(ref _pagoSeleccionado, value);
                CargarDetallePagoCommand.Execute(null);
                ((IRelayCommand)ContabilizarPagoCommand).NotifyCanExecuteChanged();
            }
        }

        private string _titulo;
        public string Titulo
        {
            get => _titulo; set => SetProperty(ref _titulo, value);
        }

        public ICommand CargarDetallePagoCommand { get; private set; }
        private async void OnCargarDetallePago()
        {
            if (PagoSeleccionado == null)
            {
                return;
            }
            try
            {
                EstaOcupado = true;
                await Task.Run(() =>
                {
                    CabeceraDetallePagoCanalExterno cabeceraPago = AmazonApiFinancesService.LeerFinancialEvents(PagoSeleccionado.PagoExternalId, NumeroMaxGruposEventos);
                    PagoSeleccionado.AjusteRetencion = cabeceraPago.AjusteRetencion;
                    PagoSeleccionado.RestoAjustes = cabeceraPago.RestoAjustes;
                    PagoSeleccionado.Comision = cabeceraPago.Comision;
                    PagoSeleccionado.Publicidad = cabeceraPago.Publicidad;
                    PagoSeleccionado.FacturaPublicidad = cabeceraPago.FacturaPublicidad;
                    PagoSeleccionado.DetallesPago = cabeceraPago.DetallePagos;
                    if (PagoSeleccionado.MonedaOriginal != Constantes.Empresas.MONEDA_CONTABILIDAD)
                    {
                        if (PagoSeleccionado.CambioDivisas == 1M)
                        {
                            PagoCanalExterno pagoCambio = ListaPagos.Where(p => p.FechaFinal > PagoSeleccionado.FechaFinal && p.CambioDivisas != 1M).OrderBy(p => p.FechaFinal).FirstOrDefault();
                            if (pagoCambio != null)
                            {
                                PagoSeleccionado.CambioDivisas = pagoCambio.CambioDivisas;
                            }
                            else
                            {
                                try
                                {
                                    PagoSeleccionado.CambioDivisas = AmazonApiOrdersService.CalculaDivisa(PagoSeleccionado.MonedaOriginal, Constantes.Empresas.MONEDA_CONTABILIDAD);
                                }
                                catch { }
                            }
                        }
                        PagoSeleccionado.Importe = Math.Round(PagoSeleccionado.ImporteOriginal * PagoSeleccionado.CambioDivisas, 2, MidpointRounding.AwayFromZero);
                        PagoSeleccionado.ImporteRecibidoBanco = PagoSeleccionado.Importe;
                        PagoSeleccionado.AjusteRetencion = Math.Round(PagoSeleccionado.AjusteRetencion * PagoSeleccionado.CambioDivisas, 2, MidpointRounding.AwayFromZero);
                        PagoSeleccionado.RestoAjustes = Math.Round(PagoSeleccionado.RestoAjustes * PagoSeleccionado.CambioDivisas, 2, MidpointRounding.AwayFromZero);
                        PagoSeleccionado.Comision = Math.Round(PagoSeleccionado.Comision * PagoSeleccionado.CambioDivisas, 2, MidpointRounding.AwayFromZero);
                        PagoSeleccionado.Publicidad = Math.Round(PagoSeleccionado.Publicidad * PagoSeleccionado.CambioDivisas, 2, MidpointRounding.AwayFromZero);
                        foreach (DetallePagoCanalExterno detalle in PagoSeleccionado.DetallesPago)
                        {
                            detalle.Comisiones = Math.Round(detalle.Comisiones * PagoSeleccionado.CambioDivisas, 2, MidpointRounding.AwayFromZero);
                            detalle.Importe = Math.Round(detalle.Importe * PagoSeleccionado.CambioDivisas, 2, MidpointRounding.AwayFromZero);
                            detalle.Promociones = Math.Round(detalle.Promociones * PagoSeleccionado.CambioDivisas, 2, MidpointRounding.AwayFromZero);
                        }
                    }
                });

                OnPropertyChanged(nameof(PagoSeleccionado));
            }
            catch (Exception ex)
            {
                dialogService.ShowError(ex.Message);
            }
            finally
            {
                EstaOcupado = false;
            }

        }

        public ICommand CargarPagosCommand { get; private set; }
        private async void OnCargarPagos()
        {
            try
            {
                EstaOcupado = true;
                var listaProvisional = AmazonApiFinancesService.LeerFinancialEventGroups(FechaDesde, NumeroMaxGruposEventos);
                ListaPagos = await _servicio.BuscarAsientos(listaProvisional);
            }
            catch (Exception ex)
            {
                dialogService.ShowError(ex.Message);
            }
            finally
            {
                EstaOcupado = false;
            }

        }

        public ICommand ContabilizarPagoCommand { get; private set; }
        private bool CanContabilizarPago()
        {
            return PagoSeleccionado != null;
        }
        private async void OnContabilizarPago()
        {
            bool continuar = dialogService.ShowConfirmationAnswer("Contabilizar pago", "¿Desea contabilizar el pago?");

            if (!continuar)
            {
                return;
            }

            EstaOcupado = true;

            try
            {
                // NestoAPI#322: se contabiliza a través de la API para que líneas + prdContabilizar
                // vayan en UNA transacción del servidor: si algo falla no quedan apuntes huérfanos
                // en PreContabilidad y el error queda en ELMAH con el diagnóstico de quién bloquea.
                // (El flujo antiguo con TransactionScope + Task.Run no cubría el SaveChanges:
                // faltaba TransactionScopeAsyncFlowOption y los apuntes se confirmaban sueltos.)
                // Diferencia de cambio por pedido (Carlos 03/12/26): ReglaDiferenciaCambioAmazon.Calcular necesita el prepago en
                // euros de cada AmazonOrderId y hoy la API no tiene endpoint que lo dé (ver CLAUDE.md). Cuando lo tenga:
                //   var cambio = ReglaDiferenciaCambioAmazon.Calcular(PagoSeleccionado.MonedaOriginal, PagoSeleccionado.DetallesPago, prepagos);
                //   avisar de cambio.Avisos y pasar cambio.Ajustes aquí abajo.
                List<PreContabilidadDTO> apuntes = GenerarApuntesContables(PagoSeleccionado);
                _ = await _contabilidadService.Contabilizar(apuntes);
                CargarPagosCommand.Execute(null);
            }
            catch (Exception ex)
            {
                EstaOcupado = false;
                dialogService.ShowError(ex.Message);
                return;
            }

            // Buscamos los nº de orden y liquidamos
            // A desarrollar cuando ya todo lo pendiente del proveedor hecho automático

            EstaOcupado = false;
            dialogService.ShowNotification("Pago contabilizado", "Se ha contabilizado correctamente el pago");

        }

        /// <param name="ajustesCambio">Diferencias de cambio por pedido (ReglaDiferenciaCambioAmazon); null o vacío = ninguna.</param>
        internal static List<PreContabilidadDTO> GenerarApuntesContables(PagoCanalExterno pago,
            IEnumerable<ReglaDiferenciaCambioAmazon.AjusteCambio> ajustesCambio = null)
        {
            var apuntes = new List<PreContabilidadDTO>();
            string nombreMarket = pago.DetallesPago.Any()
                ? DatosMarkets.Buscar(DatosMarkets.Mercados.Single(m => m.CuentaContablePago == pago.DetallesPago.First().CuentaContablePago).Id).NombreMarket
                : "sin detalle";
            string documento = "AMZ" + pago.FechaPago.ToString("ddMMyy");
            DateOnly fechaPago = DateOnly.FromDateTime(pago.FechaPago);

            // Asiento 1: Pago (Proveedor + Banco + Diferencia cambio)
            if (pago.Importe != 0)
            {
                apuntes.Add(new PreContabilidadDTO
                {
                    Empresa = Constantes.Empresas.EMPRESA_DEFECTO,
                    Diario = Constantes.DiariosContables.DIARIO_PAGO_REEMBOLSOS,
                    Asiento = 1,
                    Fecha = fechaPago,
                    FechaVto = fechaPago,
                    TipoApunte = Constantes.TiposApunte.PAGO,
                    TipoCuenta = Constantes.TiposCuenta.PROVEEDOR,
                    Cuenta = Constantes.Proveedores.Especiales.PROVEEDOR_AMAZON,
                    Contacto = Constantes.Proveedores.Especiales.CONTACTO_PROVEEDOR_AMAZON,
                    Concepto = string.Format("Pago {0}", nombreMarket),
                    Haber = pago.Importe,
                    Documento = documento,
                    FacturaProveedor = Strings.Right(pago.PagoExternalId, 20),
                    Delegacion = Constantes.Empresas.DELEGACION_DEFECTO,
                    FormaVenta = Constantes.Empresas.FORMA_VENTA_DEFECTO
                });

                decimal importeBanco = pago.ImporteRecibidoBanco != 0
                    ? pago.ImporteRecibidoBanco
                    : pago.Importe;
                apuntes.Add(new PreContabilidadDTO
                {
                    Empresa = Constantes.Empresas.EMPRESA_DEFECTO,
                    Diario = Constantes.DiariosContables.DIARIO_PAGO_REEMBOLSOS,
                    Asiento = 1,
                    Fecha = fechaPago,
                    FechaVto = fechaPago,
                    TipoApunte = Constantes.TiposApunte.PAGO,
                    TipoCuenta = Constantes.TiposCuenta.CUENTA_CONTABLE,
                    Cuenta = BANCO_AMAZON,
                    Concepto = string.Format("Pago {0}", nombreMarket),
                    Debe = importeBanco,
                    Documento = documento,
                    FacturaProveedor = Strings.Right(pago.PagoExternalId, 20),
                    Delegacion = Constantes.Empresas.DELEGACION_DEFECTO,
                    FormaVenta = Constantes.Empresas.FORMA_VENTA_DEFECTO
                });

                decimal diferenciaCambio = importeBanco - pago.Importe;
                if (diferenciaCambio != 0)
                {
                    apuntes.Add(new PreContabilidadDTO
                    {
                        Empresa = Constantes.Empresas.EMPRESA_DEFECTO,
                        Diario = Constantes.DiariosContables.DIARIO_PAGO_REEMBOLSOS,
                        Asiento = 1,
                        Fecha = fechaPago,
                        FechaVto = fechaPago,
                        TipoApunte = Constantes.TiposApunte.PAGO,
                        TipoCuenta = Constantes.TiposCuenta.CUENTA_CONTABLE,
                        Cuenta = diferenciaCambio > 0 ? CUENTA_DIFERENCIA_POSITIVA_CAMBIO : CUENTA_DIFERENCIA_NEGATIVA_CAMBIO,
                        Concepto = string.Format("Dif. cambio {0}", nombreMarket),
                        Debe = diferenciaCambio < 0 ? -diferenciaCambio : 0,
                        Haber = diferenciaCambio > 0 ? diferenciaCambio : 0,
                        Documento = documento,
                        FacturaProveedor = Strings.Right(pago.PagoExternalId, 20),
                        Delegacion = Constantes.Empresas.DELEGACION_DEFECTO,
                        FormaVenta = Constantes.Empresas.FORMA_VENTA_DEFECTO
                    });
                }
            }

            // Asiento 2: Liquidación pagos
            if (pago.TotalDetallePagos != 0)
            {
                apuntes.Add(new PreContabilidadDTO
                {
                    Empresa = Constantes.Empresas.EMPRESA_DEFECTO,
                    Diario = Constantes.DiariosContables.DIARIO_PAGO_REEMBOLSOS,
                    Asiento = 2,
                    Fecha = fechaPago,
                    FechaVto = fechaPago,
                    TipoApunte = Constantes.TiposApunte.PAGO,
                    TipoCuenta = Constantes.TiposCuenta.PROVEEDOR,
                    Cuenta = Constantes.Proveedores.Especiales.PROVEEDOR_AMAZON,
                    Contacto = Constantes.Proveedores.Especiales.CONTACTO_PROVEEDOR_AMAZON,
                    Concepto = string.Format("Liq. Pagos {0}. Retenido {1}", nombreMarket, (-pago.AjusteRetencion).ToString("C")),
                    Debe = pago.TotalDetallePagos,
                    Documento = documento,
                    FacturaProveedor = Strings.Right(pago.PagoExternalId, 20),
                    Delegacion = Constantes.Empresas.DELEGACION_DEFECTO,
                    FormaVenta = Constantes.Empresas.FORMA_VENTA_DEFECTO
                });
            }

            // Asiento 3: Gastos (proveedor)
            if (-pago.TotalDetalleComisiones - pago.Comision - pago.TotalDetallePromociones - pago.Publicidad != 0)
            {
                apuntes.Add(new PreContabilidadDTO
                {
                    Empresa = Constantes.Empresas.EMPRESA_DEFECTO,
                    Diario = Constantes.DiariosContables.DIARIO_PAGO_REEMBOLSOS,
                    Asiento = 3,
                    Fecha = fechaPago,
                    FechaVto = fechaPago,
                    TipoApunte = Constantes.TiposApunte.PAGO,
                    TipoCuenta = Constantes.TiposCuenta.PROVEEDOR,
                    Cuenta = Constantes.Proveedores.Especiales.PROVEEDOR_AMAZON,
                    Contacto = Constantes.Proveedores.Especiales.CONTACTO_PROVEEDOR_AMAZON,
                    Concepto = string.Format("Gastos {0}", nombreMarket),
                    Haber = -pago.TotalDetalleComisiones - pago.Comision - pago.TotalDetallePromociones - pago.Publicidad,
                    Documento = documento,
                    FacturaProveedor = Strings.Right(pago.PagoExternalId, 20),
                    Delegacion = Constantes.Empresas.DELEGACION_DEFECTO,
                    FormaVenta = Constantes.Empresas.FORMA_VENTA_DEFECTO
                });
            }

            if (pago.Comision != 0)
            {
                apuntes.Add(new PreContabilidadDTO
                {
                    Empresa = Constantes.Empresas.EMPRESA_DEFECTO,
                    Diario = Constantes.DiariosContables.DIARIO_PAGO_REEMBOLSOS,
                    Asiento = 3,
                    Fecha = fechaPago,
                    FechaVto = fechaPago,
                    TipoApunte = Constantes.TiposApunte.PAGO,
                    TipoCuenta = Constantes.TiposCuenta.CUENTA_CONTABLE,
                    Cuenta = CUENTA_COMISIONES,
                    Concepto = string.Format("Comisiones Cabecera {0}", nombreMarket),
                    Debe = -pago.Comision,
                    Documento = documento,
                    FacturaProveedor = Strings.Right(pago.PagoExternalId, 20),
                    Delegacion = Constantes.Empresas.DELEGACION_DEFECTO,
                    FormaVenta = Constantes.Empresas.FORMA_VENTA_DEFECTO,
                    CentroCoste = "CA", // Esto hay que meejorarlo
                    Departamento = "ADM"
                });
            }

            if (pago.Publicidad != 0)
            {
                apuntes.Add(new PreContabilidadDTO
                {
                    Empresa = Constantes.Empresas.EMPRESA_DEFECTO,
                    Diario = Constantes.DiariosContables.DIARIO_PAGO_REEMBOLSOS,
                    Asiento = 3,
                    Fecha = fechaPago,
                    FechaVto = fechaPago,
                    TipoApunte = Constantes.TiposApunte.PAGO,
                    TipoCuenta = Constantes.TiposCuenta.PROVEEDOR,
                    Cuenta = Constantes.Proveedores.Especiales.PROVEEDOR_AMAZON,
                    Contacto = Constantes.Proveedores.Especiales.CONTACTO_PROVEEDOR_AMAZON,
                    Concepto = string.Format("Publicidad {0} {1}", nombreMarket, pago.FacturaPublicidad),
                    Debe = -pago.Publicidad,
                    Documento = documento,
                    FacturaProveedor = Strings.Right(pago.PagoExternalId, 20),
                    Delegacion = Constantes.Empresas.DELEGACION_DEFECTO,
                    FormaVenta = Constantes.Empresas.FORMA_VENTA_DEFECTO
                });
            }

            // Detalle por pedido
            foreach (DetallePagoCanalExterno detalle in pago.DetallesPago)
            {
                if (detalle.Importe != 0)
                {
                    apuntes.Add(new PreContabilidadDTO
                    {
                        Empresa = Constantes.Empresas.EMPRESA_DEFECTO,
                        Diario = Constantes.DiariosContables.DIARIO_PAGO_REEMBOLSOS,
                        Asiento = 2,
                        Fecha = fechaPago,
                        FechaVto = fechaPago,
                        TipoApunte = Constantes.TiposApunte.PAGO,
                        TipoCuenta = Constantes.TiposCuenta.CUENTA_CONTABLE,
                        Cuenta = detalle.CuentaContablePago,
                        Concepto = string.Format("Liq. Pago Pedido {0}", detalle.ExternalId),
                        Haber = detalle.Importe,
                        Documento = documento,
                        FacturaProveedor = Strings.Right(pago.PagoExternalId, 20),
                        Delegacion = Constantes.Empresas.DELEGACION_DEFECTO,
                        FormaVenta = Constantes.Empresas.FORMA_VENTA_DEFECTO
                    });
                }


                // NestoAPI#390: la promoción es menos ingreso del pedido, NO una comisión
                // facturable (la factura mensual de Amazon no la incluye). Va a la cuenta
                // de pago del marketplace, la misma del prepago y la liquidación, para que
                // el grupo del pedido salde exacto por AmazonOrderId: Amazon liquida el
                // precio SIN promo y la descuenta aquí (prepago - liq. + promo = 0).
                if (detalle.Promociones != 0)
                {
                    apuntes.Add(new PreContabilidadDTO
                    {
                        Empresa = Constantes.Empresas.EMPRESA_DEFECTO,
                        Diario = Constantes.DiariosContables.DIARIO_PAGO_REEMBOLSOS,
                        Asiento = 3,
                        Fecha = fechaPago,
                        FechaVto = fechaPago,
                        TipoApunte = Constantes.TiposApunte.PAGO,
                        TipoCuenta = Constantes.TiposCuenta.CUENTA_CONTABLE,
                        Cuenta = detalle.CuentaContablePago,
                        Concepto = string.Format("Liq. Promociones {0}", detalle.ExternalId),
                        Debe = -detalle.Promociones,
                        Documento = documento,
                        FacturaProveedor = Strings.Right(pago.PagoExternalId, 20),
                        Delegacion = Constantes.Empresas.DELEGACION_DEFECTO,
                        FormaVenta = Constantes.Empresas.FORMA_VENTA_DEFECTO
                    });
                }
            }

            // Carlos 03/12/26: diferencia de cambio de cada pedido en otra divisa, en el asiento de la liquidación (2). La cuenta de
            // pago del pedido queda a cero (prepago − liq. + promo ± dif. = 0) y el concepto lleva el AmazonOrderId para el cuadre.
            foreach (ReglaDiferenciaCambioAmazon.AjusteCambio ajuste in ajustesCambio ?? Enumerable.Empty<ReglaDiferenciaCambioAmazon.AjusteCambio>())
            {
                decimal diferencia = ajuste.Diferencia;
                if (diferencia == 0)
                {
                    continue;
                }
                string concepto = string.Format("Dif. cambio Pedido {0}", ajuste.AmazonOrderId);
                apuntes.Add(new PreContabilidadDTO
                {
                    Empresa = Constantes.Empresas.EMPRESA_DEFECTO,
                    Diario = Constantes.DiariosContables.DIARIO_PAGO_REEMBOLSOS,
                    Asiento = 2,
                    Fecha = fechaPago,
                    FechaVto = fechaPago,
                    TipoApunte = Constantes.TiposApunte.PAGO,
                    TipoCuenta = Constantes.TiposCuenta.CUENTA_CONTABLE,
                    Cuenta = ajuste.CuentaPago,
                    Concepto = concepto,
                    Debe = diferencia < 0 ? -diferencia : 0,
                    Haber = diferencia > 0 ? diferencia : 0,
                    Documento = documento,
                    FacturaProveedor = Strings.Right(pago.PagoExternalId, 20),
                    Delegacion = Constantes.Empresas.DELEGACION_DEFECTO,
                    FormaVenta = Constantes.Empresas.FORMA_VENTA_DEFECTO
                });
                apuntes.Add(new PreContabilidadDTO
                {
                    Empresa = Constantes.Empresas.EMPRESA_DEFECTO,
                    Diario = Constantes.DiariosContables.DIARIO_PAGO_REEMBOLSOS,
                    Asiento = 2,
                    Fecha = fechaPago,
                    FechaVto = fechaPago,
                    TipoApunte = Constantes.TiposApunte.PAGO,
                    TipoCuenta = Constantes.TiposCuenta.CUENTA_CONTABLE,
                    Cuenta = diferencia > 0 ? CUENTA_DIFERENCIA_NEGATIVA_CAMBIO : CUENTA_DIFERENCIA_POSITIVA_CAMBIO,
                    Concepto = concepto,
                    Debe = diferencia > 0 ? diferencia : 0,
                    Haber = diferencia < 0 ? -diferencia : 0,
                    Documento = documento,
                    FacturaProveedor = Strings.Right(pago.PagoExternalId, 20),
                    Delegacion = Constantes.Empresas.DELEGACION_DEFECTO,
                    FormaVenta = Constantes.Empresas.FORMA_VENTA_DEFECTO
                });
            }

            // NestoAPI#390: las comisiones que Amazon descuenta en la liquidación ya no
            // van a la cuenta 555 del marketplace: son un pago a cuenta al proveedor 999
            // (Amazon EU), que es quien emite la factura mensual de comisiones
            // (SubirFacturas la deja pendiente en su cartera). La compensación
            // factura-pagos se hace en ExtractoProveedor, con los residuos a la vista.
            decimal comisionesDetalle = -pago.TotalDetalleComisiones;
            if (comisionesDetalle != 0)
            {
                apuntes.Add(new PreContabilidadDTO
                {
                    Empresa = Constantes.Empresas.EMPRESA_DEFECTO,
                    Diario = Constantes.DiariosContables.DIARIO_PAGO_REEMBOLSOS,
                    Asiento = 3,
                    Fecha = fechaPago,
                    FechaVto = fechaPago,
                    TipoApunte = Constantes.TiposApunte.PAGO,
                    TipoCuenta = Constantes.TiposCuenta.PROVEEDOR,
                    Cuenta = Constantes.Proveedores.Especiales.PROVEEDOR_AMAZON_EU,
                    Contacto = Constantes.Proveedores.Especiales.CONTACTO_PROVEEDOR_AMAZON,
                    Concepto = string.Format("Liq. comisiones {0}", nombreMarket),
                    Debe = comisionesDetalle,
                    Documento = documento,
                    FacturaProveedor = Strings.Right(pago.PagoExternalId, 20),
                    Delegacion = Constantes.Empresas.DELEGACION_DEFECTO,
                    FormaVenta = Constantes.Empresas.FORMA_VENTA_DEFECTO
                });
            }

            return apuntes;
        }
    }
}

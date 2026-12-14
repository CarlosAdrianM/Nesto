using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Collections.ObjectModel;
using Nesto.Modulos.CanalesExternos.Models;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Models;
using FikaAmazonAPI.AmazonSpApiSDK.Models.Orders;
using static FikaAmazonAPI.AmazonSpApiSDK.Models.Orders.Order;
using Nesto.Models.Nesto.Models;
using System.Linq;
using FikaAmazonAPI.AmazonSpApiSDK.Models.FbaSmallandLight;
using System.Globalization;

namespace Nesto.Modulos.CanalesExternos
{
    public class CanalExternoPedidosAmazon : ICanalExternoPedidos
    {

        private const string EMPRESA_DEFECTO = "1";
        private const string FORMA_VENTA_AMAZON = "STK";
        private const string ALMACEN_NV = "ALG";
        private const string ALMACEN_AMAZON = "AMZ";
        private const string DELEGACION_AMAZON = "ALG";
        private const string VENDEDOR_AMAZON = "NV";
        private const string IVA_GENERAL = "G21";
        private const string IVA_REDUCIDO = "R10";
        private const string IVA_EXPORTACION = "IM";
        private const string IVA_EXENTO = "EX";
        private decimal PORCENTAJE_IVA_GENERAL = 1.21M;
        private decimal PORCENTAJE_IVA_REDUCIDO = 1.10M;

        private IConfiguracion configuracion;
        private readonly Interfaces.IClientesPorTelefonoService clientesPorTelefono;

        // Nesto#499: confirma el envío sin esperar al procesamiento del feed; el resultado se comprueba en segundo plano.
        private readonly ApisExternas.ConfirmadorEnviosAmazon confirmadorEnvios;

        public CanalExternoPedidosAmazon(IConfiguracion configuracion, Interfaces.IClientesPorTelefonoService clientesPorTelefono,
            ApisExternas.IAvisoConfirmacionAmazon avisoConfirmacion = null)
        {
            this.configuracion = configuracion;
            this.clientesPorTelefono = clientesPorTelefono;
            confirmadorEnvios = new ApisExternas.ConfirmadorEnviosAmazon(avisoConfirmacion);
        }

        public async Task<ObservableCollection<PedidoCanalExterno>> GetAllPedidosAsync(DateTime fechaDesde, int numeroMaxPedidos)
        {
            List<Order> listaAmazon = await AmazonApiOrdersService.Ejecutar(fechaDesde, numeroMaxPedidos);
            AmazonApiOrdersService.LogDiag($"GetAllPedidosAsync: recibidos {listaAmazon.Count} pedidos de Ejecutar, " +
                $"de los cuales {listaAmazon.Count(o => o.MarketplaceId == AmazonApiOrdersService.MARKETPLACE_AE)} de Amazon.ae");


            ObservableCollection<PedidoCanalExterno> listaNesto = new ObservableCollection<PedidoCanalExterno>();
            await Task.Run(async () =>
            {
                foreach (Order order in listaAmazon)
                {
                    bool esAe = order.MarketplaceId == AmazonApiOrdersService.MARKETPLACE_AE;
                    if (order.OrderTotal != null && order.OrderTotal.CurrencyCode != Constantes.Empresas.MONEDA_CONTABILIDAD)
                    {
                        try
                        {
                            CambioDivisas = AmazonApiOrdersService.CalculaDivisa(order.OrderTotal.CurrencyCode, Constantes.Empresas.MONEDA_CONTABILIDAD);
                            if (esAe)
                            {
                                AmazonApiOrdersService.LogDiag($"GetAllPedidosAsync: Amazon.ae {order.AmazonOrderId} " +
                                    $"cambio {order.OrderTotal.CurrencyCode}->EUR = {CambioDivisas}");
                            }
                        }
                        catch (Exception exDivisa)
                        {
                            AmazonApiOrdersService.LogDiag($"GetAllPedidosAsync: DESCARTADO {order.AmazonOrderId} " +
                                $"(marketplace={order.MarketplaceId}, moneda={order.OrderTotal.CurrencyCode}) " +
                                $"por fallo de conversi�n de divisa: {exDivisa.Message}");
                            continue;
                        }
                    }
                    else
                    {
                        CambioDivisas = 1;
                    }
                    // Nesto#340: la búsqueda por teléfono va por la API (sin EF), fuera del
                    // CultureInfoScope de TransformarPedido para no cruzar un await con él
                    Interfaces.ClientePorTelefono cliente = await BuscarClienteAsync(order.ShippingAddress?.Phone).ConfigureAwait(false);
                    PedidoCanalExterno pedidoExterno = TransformarPedido(order, cliente);
                    pedidoExterno.Observaciones = "Phone:";
                    pedidoExterno.Observaciones += !string.IsNullOrEmpty(pedidoExterno.TelefonoFijo) ? " " + pedidoExterno.TelefonoFijo : "";
                    pedidoExterno.Observaciones += !string.IsNullOrEmpty(pedidoExterno.TelefonoMovil) ? " " + pedidoExterno.TelefonoMovil : "";
                    pedidoExterno.Observaciones += " " + pedidoExterno.PedidoCanalId;
                    //List<OrderItem> lineasAmazon = AmazonApiOrdersService.CargarLineas(order.AmazonOrderId);
                    //pedidoExterno.Pedido.Lineas = TransformarLineas(lineasAmazon, order.FulfillmentChannel, pedidoExterno.Pedido.iva);
                    listaNesto.Add(pedidoExterno);
                }
            });
            
            return listaNesto;
        }

        public async Task<PedidoCanalExterno> GetPedido(string Id)
        {
            throw new NotImplementedException();
        }

        private PedidoCanalExterno TransformarPedido(Order order, Interfaces.ClientePorTelefono cliente)
        {
            using (new CultureInfoScope("en-US"))
            {
                decimal orderTotal = Convert.ToDecimal(order.OrderTotal?.Amount) * CambioDivisas;
                PedidoCanalExterno pedidoExterno = new PedidoCanalExterno();
                PedidoVentaDTO pedidoSalida = new PedidoVentaDTO();

                pedidoSalida.empresa = "1";
                pedidoSalida.origen = "1";
                string telefonoCliente = order.ShippingAddress?.Phone;
                pedidoSalida.cliente = cliente.Cliente;
                pedidoSalida.contacto = cliente.Contacto;
                pedidoSalida.contactoCobro = cliente.ContactoCobro;
                pedidoSalida.vendedor = cliente.Vendedor;
                pedidoSalida.comentarioPicking = cliente.ComentarioPicking;

                pedidoSalida.iva = cliente.Iva;
                string numeroOrderAmazon = order.AmazonOrderId;
                if (order.FulfillmentChannel == FulfillmentChannelEnum.AFN)
                {
                    numeroOrderAmazon = "FBA " + numeroOrderAmazon;
                }
                pedidoSalida.comentarios = numeroOrderAmazon + " \r\n";
                pedidoSalida.comentarios += order.ShippingAddress?.Name?.ToString().ToUpper() + "\r\n";
                pedidoSalida.comentarios += order.BuyerInfo.BuyerEmail?.ToString() + "\r\n";
                pedidoSalida.comentarios += order.ShippingAddress?.AddressLine1?.ToString().ToUpper() + "\r\n";
                pedidoSalida.comentarios += order.ShippingAddress?.AddressLine2 != null ? order.ShippingAddress?.AddressLine2?.ToString().ToUpper() + "\r\n" : "";
                pedidoSalida.comentarios += order.ShippingAddress?.AddressLine3 != null ? order.ShippingAddress?.AddressLine3?.ToString().ToUpper() + "\r\n" : "";
                pedidoSalida.comentarios += order.ShippingAddress?.PostalCode?.ToString().ToUpper() + " ";
                pedidoSalida.comentarios += order.ShippingAddress?.City?.ToString().ToUpper() + " (";
                pedidoSalida.comentarios += order.ShippingAddress?.StateOrRegion?.ToString().ToUpper() + ")\r\n";

                pedidoSalida.comentarios += telefonoCliente != null ? telefonoCliente.ToUpper() + "\r\n" : "";
                pedidoSalida.comentarios += "Cumplimiento por " + (order.FulfillmentChannel == FulfillmentChannelEnum.AFN ? "Amazon" : "Nueva Visión") + "\r\n";
                if (order.IsBusinessOrder == true)
                {
                    pedidoSalida.comentarios += "*** PEDIDO AMAZON BUSINESS (cliente empresarial) ***\r\n";
                }
                if (!string.IsNullOrWhiteSpace(order.SellerOrderId) && order.SellerOrderId != order.AmazonOrderId)
                {
                    pedidoSalida.comentarios += "N/ Pedido: " + order.SellerOrderId + "\r\n";
                }
                if (order.OrderTotal != null && order.OrderTotal.CurrencyCode != Constantes.Empresas.MONEDA_CONTABILIDAD)
                {
                    pedidoSalida.comentarios += string.Format("Importe original: {0} {1} (cambio {2})", order.OrderTotal.Amount.ToString(), order.OrderTotal.CurrencyCode, CambioDivisas.ToString()) + "\r\n";
                }
                pedidoSalida.comentarios += "TOTAL PEDIDO: " + orderTotal.ToString("C", new System.Globalization.CultureInfo("es-ES"));

                pedidoSalida.fecha = DateTimeOffset.Parse(order.PurchaseDate).UtcDateTime;
                pedidoSalida.formaPago = "TRN";
                pedidoSalida.plazosPago = "PRE";
                pedidoSalida.ruta = "00";
                pedidoSalida.serie = "NV";
                pedidoSalida.periodoFacturacion = "NRM";
                pedidoSalida.servirJunto = true;
                pedidoSalida.modoServicio = ModosServicio.TODO_JUNTO; // NestoAPI#482: un pedido de marketplace sale de una vez; sin modo la API lo pondría en el 3

                pedidoSalida.Usuario = configuracion.usuario;

                pedidoExterno.Pedido = pedidoSalida;
                pedidoExterno.PedidoCanalId = numeroOrderAmazon;
                if (Int32.TryParse(order.SellerOrderId, out int numValue))
                {
                    pedidoExterno.PedidoNestoId = numValue;
                }
                pedidoExterno.Nombre = order.ShippingAddress?.Name?.ToString().ToUpper();
                pedidoExterno.CorreoElectronico = order.BuyerInfo.BuyerEmail?.ToString();
                pedidoExterno.Direccion = order.ShippingAddress?.AddressLine1?.ToString().ToUpper();
                pedidoExterno.Direccion += order.ShippingAddress?.AddressLine2 != null ? " " + order.ShippingAddress?.AddressLine2?.ToString().ToUpper() : "";
                pedidoExterno.Direccion += order.ShippingAddress?.AddressLine3 != null ? " " + order.ShippingAddress?.AddressLine3?.ToString().ToUpper() : "";
                pedidoExterno.CodigoPostal = order.ShippingAddress?.PostalCode?.ToString().ToUpper();
                pedidoExterno.Poblacion = order.ShippingAddress?.City?.ToString().ToUpper();
                pedidoExterno.Provincia = order.ShippingAddress?.StateOrRegion?.ToString().ToUpper();
                pedidoExterno.TelefonoFijo = order.ShippingAddress?.Phone?.ToString().ToUpper();
                pedidoExterno.PaisISO = order.ShippingAddress?.CountryCode?.ToString().ToUpper();
                if (pedidoExterno.PaisISO == "GB")
                {
                    pedidoExterno.Pedido.iva = IVA_EXPORTACION;
                }
                pedidoExterno.Almacen = order.FulfillmentChannel == FulfillmentChannelEnum.AFN ? ALMACEN_AMAZON : ALMACEN_NV;
                pedidoExterno.EsPedidoEmpresa = order.IsBusinessOrder == true;
                // Caso 932434: para quitar del prepago el impuesto que recauda Amazon cuando se lean las líneas (GetLineas)
                pedidoExterno.TotalPedidoDivisa = order.OrderTotal == null ? (decimal?)null : Convert.ToDecimal(order.OrderTotal.Amount);
                pedidoExterno.CambioDivisasPedido = CambioDivisas;

                PrepagoDTO prepago = new PrepagoDTO
                {
                    Importe = orderTotal,
                    CuentaContable = DatosMarkets.Buscar(order.MarketplaceId).CuentaContablePago,
                    ConceptoAdicional = string.Format("{0} {1}", DatosMarkets.Buscar(order.MarketplaceId).NombreMarket, numeroOrderAmazon),
                    // Medida 3 de los prepagos (NestoAPI, 01/12/26): es lo que hay en el banco; la API no deja tocarlo ni quitarlo
                    Origen = PrepagoDTO.ORIGEN_CANAL_EXTERNO
                };

                if (prepago.ConceptoAdicional.Length > 50)
                {
                    prepago.ConceptoAdicional = prepago.ConceptoAdicional.Substring(0, 50);
                }

                pedidoExterno.Pedido.Prepagos.Add(prepago);


                return pedidoExterno;
            }
        }

        // Nesto#340: la búsqueda por teléfono va por GET api/Clientes/PorTelefono (el filtro de
        // empresa por defecto y Estado >= 0 lo aplica el servidor). Si la API falla, el pedido
        // sale con el cliente genérico de Amazon, igual que cuando no hay coincidencias.
        private async Task<Interfaces.ClientePorTelefono> BuscarClienteAsync(string telefonoCliente)
        {
            Interfaces.ClientePorTelefono CLIENTE_AMAZON = new()
            {
                Cliente = "32624",
                Contacto = "0",
                ContactoCobro = "0",
                Vendedor = "NV",
                Iva = "G21"
            };

            if (string.IsNullOrWhiteSpace(telefonoCliente))
            {
                return CLIENTE_AMAZON;
            }

            Telefono telefono = new(telefonoCliente, true);
            foreach (string t in telefono.TodosLosTelefonos)
            {
                try
                {
                    var encontrados = await clientesPorTelefono.BuscarClientesPorTelefonoAsync(t).ConfigureAwait(false);
                    if (encontrados.Count > 0)
                    {
                        return encontrados[0];
                    }
                }
                catch (Exception ex)
                {
                    AmazonApiOrdersService.LogDiag($"BuscarClienteAsync: fallo buscando '{t}' en la API ({ex.Message}); se usa el cliente genérico");
                    break;
                }
            }

            return CLIENTE_AMAZON;
        }

        private string LimpiarTelefono(string telefonoCliente)
        {
            return telefonoCliente;
        }

        /// <param name="sinIva">El pedido va sin IVA aunque la cabecera no sea «IM» (Amazon recauda el impuesto y la cabecera es «EX»,
        /// ReglaFiscalImpuestoRecaudadoAmazon): base = importe al 0 %. El TIPO de las líneas depende de la cabecera (<see cref="TipoIvaLineaSinIva"/>).</param>
        internal ObservableCollection<LineaPedidoVentaDTO> TransformarLineas(List<OrderItem> lineasAmazon, string almacen, string iva, string divisa, bool sinIva = false)
        {
            bool exento = iva == IVA_EXPORTACION || sinIva;
            string ivaLineaExenta = TipoIvaLineaSinIva(iva);
            using (new CultureInfoScope("en-US"))
            {
                if (divisa != Constantes.Empresas.MONEDA_CONTABILIDAD)
                {
                    try
                    {
                        CambioDivisas = AmazonApiOrdersService.CalculaDivisa(divisa, Constantes.Empresas.MONEDA_CONTABILIDAD);
                    }
                    catch
                    {
                        CambioDivisas = 1;
                    }
                }
                else
                {
                    CambioDivisas = 1;
                }
                ObservableCollection<LineaPedidoVentaDTO> lineasNesto = new ObservableCollection<LineaPedidoVentaDTO>();
                foreach (OrderItem orderItem in lineasAmazon)
                {
                    decimal porcentajeIva;
                    if (exento)
                    {
                        porcentajeIva = 1;
                    }
                    else if (orderItem.SellerSKU == "42203" || orderItem.SellerSKU == "42204" || orderItem.SellerSKU == "42205")
                    {
                        porcentajeIva = PORCENTAJE_IVA_REDUCIDO;
                    }
                    else
                    {
                        porcentajeIva = PORCENTAJE_IVA_GENERAL;
                    }
                    // Caso 932434: si Amazon recauda el impuesto de la línea (facilitador), la base sale de ItemPrice − ItemTax
                    decimal baseImponible = Math.Round(ReglaImpuestoRecaudadoAmazon.PrecioProducto(orderItem) / porcentajeIva * CambioDivisas, 2, MidpointRounding.AwayFromZero);
                    short cantidad = ProcesarCantidad(orderItem);
                    LineaPedidoVentaDTO lineaNesto = new LineaPedidoVentaDTO
                    {
                        almacen = almacen,
                        AplicarDescuento = false,
                        Cantidad = cantidad,
                        delegacion = DELEGACION_AMAZON,
                        formaVenta = FORMA_VENTA_AMAZON,
                        estado = 1,
                        fechaEntrega = DateTime.Today,
                        iva = exento ? ivaLineaExenta : porcentajeIva == PORCENTAJE_IVA_REDUCIDO ? IVA_REDUCIDO : IVA_GENERAL,
                        PorcentajeIva = exento ? 0 : porcentajeIva - 1,
                        PrecioUnitario = cantidad != 0 ? Math.Round(baseImponible / cantidad, 4) : baseImponible,
                        Producto = ProcesarSKU(orderItem),
                        texto = orderItem.Title.ToUpper(),
                        tipoLinea = 1, // producto
                        vistoBueno = true,
                        Usuario = configuracion.usuario
                    };
                    // Novedades 548: si el cliente anuló el artículo antes del envío, Amazon manda la línea
                    // con QuantityOrdered = 0 (y sin importe; el OrderTotal ya no la cuenta). No se pasa a
                    // Nesto: con cantidad 0 el pedido no se podía crear. Los portes y su descuento van por
                    // su importe, como siempre (los de un artículo anulado llegan a 0 y no se añaden).
                    if (cantidad != 0)
                    {
                        lineasNesto.Add(lineaNesto);
                    }

                    if (Convert.ToDecimal(orderItem.ShippingPrice?.Amount) != 0)
                    {
                        decimal baseImponiblePortes = Math.Round(ReglaImpuestoRecaudadoAmazon.PrecioPortes(orderItem) / porcentajeIva * CambioDivisas, 2, MidpointRounding.AwayFromZero);
                        LineaPedidoVentaDTO lineaPortes = new LineaPedidoVentaDTO
                        {
                            almacen = almacen,
                            AplicarDescuento = false,
                            Cantidad = (short)1,
                            delegacion = DELEGACION_AMAZON,
                            formaVenta = FORMA_VENTA_AMAZON,
                            estado = 1,
                            fechaEntrega = DateTime.Today,
                            iva = exento ? ivaLineaExenta : IVA_GENERAL,
                            PorcentajeIva = exento ? 0 : porcentajeIva - 1,
                            PrecioUnitario = baseImponiblePortes,
                            Producto = "62400003",
                            texto = "PORTES " + orderItem.Title.ToUpper(),
                            tipoLinea = 2, // cuenta contable
                            vistoBueno = true,
                            Usuario = configuracion.usuario
                        };
                        lineasNesto.Add(lineaPortes);
                    }

                    if (Convert.ToDecimal(orderItem.ShippingDiscount?.Amount) != 0)
                    {
                        decimal baseImponibleDescuentoPortes = Math.Round(ReglaImpuestoRecaudadoAmazon.DescuentoPortes(orderItem) / porcentajeIva * CambioDivisas, 2, MidpointRounding.AwayFromZero);
                        LineaPedidoVentaDTO lineaDescuentoPortes = new LineaPedidoVentaDTO
                        {
                            almacen = almacen,
                            AplicarDescuento = false,
                            Cantidad = (short)-1,
                            delegacion = DELEGACION_AMAZON,
                            formaVenta = FORMA_VENTA_AMAZON,
                            estado = 1,
                            fechaEntrega = DateTime.Today,
                            iva = exento ? ivaLineaExenta : IVA_GENERAL,
                            PorcentajeIva = exento ? 0 : porcentajeIva - 1,
                            PrecioUnitario = baseImponibleDescuentoPortes,
                            Producto = "62400003",
                            texto = "DESCUENTO PORTES " + orderItem.Title.ToUpper(),
                            tipoLinea = 2, // cuenta contable
                            vistoBueno = true,
                            Usuario = configuracion.usuario
                        };
                        lineasNesto.Add(lineaDescuentoPortes);
                    }
                }

                return lineasNesto;
            }
        }

        /// <summary>
        /// Tipo de IVA de las líneas de un pedido que va sin IVA. Cabecera «IM» (Reino Unido): «EX», como siempre (IM + EX existe en
        /// ParametrosIVA). Cualquier otra (en la práctica «EX»: Suiza, Noruega y el resto en que Amazon recauda): «G21», que es lo que
        /// se ha hecho siempre a mano (G21 + EX está en ParametrosIVA al 0 %); EX + EX NO existe y no se da de alta (novedad 1679,
        /// pedido 406-0486570-4824349, Carlos 14/12/26). Tampoco R10 + EX, así que los productos de IVA reducido van también con «G21».
        /// </summary>
        internal static string TipoIvaLineaSinIva(string ivaCabecera)
        {
            return ivaCabecera == IVA_EXPORTACION ? IVA_EXENTO : IVA_GENERAL;
        }

        // Novedades 548: sin ninguna línea de producto (todas anuladas por el cliente) no hay pedido que crear.
        internal static void ComprobarQueTieneLineas(ICollection<LineaPedidoVentaDTO> lineas, string pedidoCanalId)
        {
            if (lineas == null || !lineas.Any(l => l.tipoLinea == 1 && l.Cantidad != 0))
            {
                throw new InvalidOperationException($"El pedido de Amazon {pedidoCanalId} no tiene ninguna línea con cantidad: lo anuló el cliente.");
            }
        }

        private static short ProcesarCantidad(OrderItem orderItem)
        {
            string producto = orderItem.SellerSKU;
            short cantidadDevolver = (short)orderItem.QuantityOrdered;
            if (producto.Contains("x"))
            {
                short cantidadReferencia;
                if (short.TryParse(producto.Split("x")[1], out cantidadReferencia))
                {
                    cantidadDevolver = (short)(cantidadDevolver * cantidadReferencia);
                }
            }
            return cantidadDevolver;
        }

        private static string ProcesarSKU(OrderItem orderItem)
        {
            string productoDevolver = orderItem.SellerSKU;
            if (productoDevolver.Contains("/"))
            {
                productoDevolver = productoDevolver.Split("/")[0];
            }
            if (productoDevolver.Contains("x"))
            {
                productoDevolver = productoDevolver.Split("x")[0];
            }
            productoDevolver = productoDevolver.EndsWith("FBA") ? productoDevolver.Substring(0, productoDevolver.Length - 3) : productoDevolver;
            return productoDevolver;
        }

        public async Task<bool> EjecutarTrasCrearPedido(PedidoCanalExterno pedido)
        {
            return await AmazonApiOrdersService.ActualizarSellerOrderId(pedido.PedidoCanalId, pedido.PedidoNestoId);            
        }

        public async Task<string> ConfirmarPedido(PedidoCanalExterno pedido)
        {
            DatosEnvioConfirmarAmazon datosEnvio = LeerDatosEnvio(pedido);
            return await confirmadorEnvios.Confirmar(new ApisExternas.ConfirmacionEnvioAmazon
            {
                AmazonOrderId = pedido.PedidoCanalId,
                PedidoNesto = pedido.PedidoNestoId,
                CodigoAgencia = datosEnvio.CodigoAgencia,
                NombreAgencia = datosEnvio.NombreAgencia,
                NombreServicio = datosEnvio.NombreServicio,
                NumeroSeguimiento = datosEnvio.NumeroSeguimiento
            });
        }

        private decimal CambioDivisas { get; set; } = 1;

        // 22/09/26 (CTT): la agencia está AUTOCONTENIDA en el servidor. NestoAPI declara por agencia el
        // CarrierName/ShippingMethod de Amazon (RegistroSeguimientoAgencias) y los manda en cada envío.
        // Aquí NO se reconoce ninguna agencia por el enlace de seguimiento: cuando el servidor no manda
        // los datos se dice qué agencia y qué envío son, para darla de alta allí, y el error va a ELMAH.
        internal const string CARRIER_CODE_OTRO = "Other";

        internal static DatosEnvioConfirmarAmazon LeerDatosEnvio(PedidoCanalExterno pedido)
        {
            var envio = pedido?.UltimoEnvio;
            if (envio == null)
            {
                throw new InvalidOperationException("El pedido no tiene ningún envío tramitado que confirmar en Amazon.");
            }
            if (string.IsNullOrWhiteSpace(envio.CarrierNameAmazon))
            {
                throw new InvalidOperationException(
                    $"La agencia «{envio.AgenciaNombre}» del envío {envio.Numero} no declara transportista para Amazon en NestoAPI " +
                    "(RegistroSeguimientoAgencias.CarrierNameAmazon). Hay que darla de alta en el servidor: Nesto no conoce agencias.");
            }
            if (string.IsNullOrWhiteSpace(envio.NumeroSeguimiento))
            {
                throw new InvalidOperationException($"El envío {envio.Numero} ({envio.AgenciaNombre}) no tiene número de seguimiento que mandar a Amazon.");
            }
            return new DatosEnvioConfirmarAmazon
            {
                // Amazon exige CarrierCode en España desde 2021: sin él acepta el feed pero no marca el
                // pedido como enviado. Si la API es anterior y no lo manda, "Other" + CarrierName.
                CodigoAgencia = string.IsNullOrWhiteSpace(envio.CarrierCodeAmazon) ? CARRIER_CODE_OTRO : envio.CarrierCodeAmazon.Trim(),
                NombreAgencia = envio.CarrierNameAmazon,
                NombreServicio = envio.ShippingMethodAmazon,
                NumeroSeguimiento = envio.NumeroSeguimiento
            };
        }

        public async Task<ICollection<LineaPedidoVentaDTO>> GetLineas(PedidoCanalExterno pedido)
        {
            ObservableCollection<LineaPedidoVentaDTO> lineas;
            List<OrderItem> lineasAmazon;
            string divisa;
            try
            {
                lineasAmazon = await AmazonApiOrdersService.CargarLineas(pedido.PedidoCanalId);
                var lineaDivisa = lineasAmazon.Where(l => l.ItemPrice != null).FirstOrDefault();
                divisa = lineaDivisa is null ? Constantes.Empresas.MONEDA_CONTABILIDAD : lineaDivisa.ItemPrice.CurrencyCode;
                // Carlos 03/12/26: si Amazon recauda el impuesto, el pedido nace con el IVA y el texto fiscal que ponía
                // Administración a mano (antes de calcular las líneas, que dependen del IVA de la cabecera)
                bool sinIva = ReglaFiscalImpuestoRecaudadoAmazon.AplicarAlPedido(pedido, lineasAmazon);
                lineas = TransformarLineas(lineasAmazon, pedido.Almacen, pedido.Pedido.iva, divisa, sinIva);
            }
            catch (Exception ex)
            {
                throw new Exception("Se ha producido un error al leer las líneas de un pedido de Amazon", ex);
            }
            // Novedades 548: fuera del try para que el aviso se vea tal cual y no como error genérico
            ComprobarQueTieneLineas(lineas, pedido.PedidoCanalId);
            // Caso 932434 (Carlos 03/12/26): el prepago sin el impuesto que recauda Amazon, y una línea informativa en el comentario
            ReglaImpuestoRecaudadoAmazon.AplicarAlPedido(pedido, lineasAmazon, divisa);
            return lineas.ToList();
        }

        internal class DatosEnvioConfirmarAmazon
        {
            public string AmazonOrderId { get; set; }
            public string CodigoAgencia { get; set; }
            public string NombreAgencia { get; set; }
            public string NombreServicio { get; set; }
            public string NumeroSeguimiento { get; set; }
        }

    }
}

public class CultureInfoScope : IDisposable
{
    private CultureInfo originalCulture;

    public CultureInfoScope(string cultureName)
    {
        originalCulture = System.Threading.Thread.CurrentThread.CurrentCulture;
        System.Threading.Thread.CurrentThread.CurrentCulture = CultureInfo.CreateSpecificCulture(cultureName);
    }

    public void Dispose()
    {
        System.Threading.Thread.CurrentThread.CurrentCulture = originalCulture;
    }
}


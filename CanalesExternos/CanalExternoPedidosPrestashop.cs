using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Models;
using Nesto.Infrastructure.Services;
using Nesto.Infrastructure.Shared;
using Nesto.Models;
using Nesto.Modulos.CanalesExternos.ApisExternas;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Nesto.Modulos.CanalesExternos
{
    /// <summary>
    /// Nesto#520: núcleo de los pedidos de una tienda Prestashop (antes era solo la de Nueva Visión). Todo el
    /// tratamiento (cliente por NIF, cobros, líneas, regalos, portes, cupones, seguimiento) es común; lo que
    /// cambia de una tienda a otra (URL, clave, autenticación, serie) lo pone la <see cref="TiendaPrestashop"/>.
    /// </summary>
    public class CanalExternoPedidosPrestashop : ICanalExternoPedidos
    {
        private readonly IConfiguracion configuracion;
        private const string EMPRESA_DEFECTO = "1";
        private const string FORMA_PAGO_CONTRAREEMBOLSO = "Pago contra reembolso";
        private const string FORMA_PAGO_CONTRAREEMBOLSO_COMISION = "Pago contra reembolso con comisión";
        private const string FORMA_PAGO_CONTRAREEMBOLSO_INGLES = "Cash on delivery";
        // Módulo codfee de la tienda: suma su comisión a los portes al cerrar el pedido (3,00 € sin IVA en todos los pedidos de 120 días, 10/12/26)
        private const string MODULO_CONTRAREEMBOLSO_COMISION = "codfee";
        internal const decimal COMISION_CONTRAREEMBOLSO_SIN_IVA = 3.00M;
        internal const decimal COMISION_CONTRAREEMBOLSO_CON_IVA = 3.63M;
        private const string FORMA_PAGO_PAYPAL = "PayPal";
        private const string FORMA_PAGO_REDSYS = "Pago con tarjeta Redsys";
        private const string FORMA_PAGO_AMAZON_PAY = "Amazon Pay";
        // Bizum sin prepago (07/09/26): desde Prestashop 4.2.7 los pedidos se confirman por
        // controllers/front/ipn.php, que guarda la etiqueta corta bizumName ("Bizum"). El flujo
        // viejo (okpayment.php) guardaba bizumDisplayName ("Bizum - Pago online"). Las dos
        // etiquetas conviven: la larga en los 1.372 pedidos anteriores al 20/08/2026.
        private const string FORMA_PAGO_BIZUM = "Bizum - Pago online";
        private const string FORMA_PAGO_BIZUM_IPN = "Bizum";
        // Nesto#565 (28/10/26): el banco activó Apple Pay y Google Pay en el mismo terminal de Redsys que tarjeta y
        // Bizum; controllers/front/ipn.php guarda la etiqueta corta de cada uno. Sin ellas, el pedido entraba como
        // transferencia y SIN prepago (lo mismo que pasó con Bizum).
        private const string FORMA_PAGO_GOOGLE_PAY = "Google Pay";
        private const string FORMA_PAGO_APPLE_PAY = "Apple Pay";
        private const string FORMA_PAGO_APLAZAME = "Aplazame";
        private const string FORMA_PAGO_MIRAVIA = "Miravia";
        // Nesto#520: la tienda de Eva Visnú cobra con el módulo de Stripe y por transferencia. Lo que
        // se hacía a mano con sus pedidos (sep-oct/26): Stripe → tarjeta prepagada en la 57200013;
        // la transferencia, prepago aparte cuando llega (como la de Nueva Visión, sin prepago al entrar).
        private const string FORMA_PAGO_STRIPE_TARJETA = "Card via Stripe";
        private const string FORMA_PAGO_STRIPE_KLARNA = "Klarna via Stripe";
        private const string FORMA_PAGO_STRIPE_LINK = "Link via Stripe";
        private const string FORMA_PAGO_TRANSFERENCIA = "Pagos por transferencia bancaria";
        private const string FORMA_PAGO_TRANSFERENCIA_INGLES = "Bank wire";

        private string formaVenta = "WEB";
        private readonly Interfaces.IClientesPorTelefonoService clientesLookup;

        private readonly PrestashopService servicio;
        private readonly IServicioChequesRegalo chequesRegalo;
        private readonly IServicioCupones cupones;
        /// <summary>
        /// Nesto#518: los cupones que han entrado como TiCKET porque ya estaban usados o anulados en Nesto, por referencia del
        /// pedido de la tienda; tras crear el pedido se le dice a NestoAPI (EjecutarTrasCrearPedido).
        /// </summary>
        private readonly Dictionary<string, (string Codigo, decimal ImporteConIva)> cuponesParaAvisar = new(StringComparer.OrdinalIgnoreCase);

        /// <param name="chequesRegalo">Nesto#533: GET api/ChequesRegalo/Cliente. Null = no se puede preguntar: las reglas
        /// NVCHEQUE-* quedan como cupón con aviso.</param>
        /// <param name="cupones">Nesto#518: GET api/Cupones/{codigo}. Null = no se puede preguntar: las reglas EV-…/MN-… quedan
        /// como TiCKET con aviso.</param>
        public CanalExternoPedidosPrestashop(IConfiguracion configuracion, Interfaces.IClientesPorTelefonoService clientesLookup, TiendaPrestashop tienda,
            IServicioChequesRegalo chequesRegalo = null, IServicioCupones cupones = null)
        {
            this.configuracion = configuracion;
            this.clientesLookup = clientesLookup;
            this.chequesRegalo = chequesRegalo;
            this.cupones = cupones;
            Tienda = tienda ?? throw new ArgumentNullException(nameof(tienda));
            servicio = new PrestashopService(tienda);
        }

        public TiendaPrestashop Tienda { get; }

        public async Task<ObservableCollection<PedidoCanalExterno>> GetAllPedidosAsync(DateTime fechaDesde, int numeroMaxPedidos)
        {
            var listaNesto = new ObservableCollection<PedidoCanalExterno>();

            var listaPrestashop = await servicio.CargarListaPedidosAsync();

            foreach (var urlPedido in listaPrestashop)
            {
                PedidoPrestashop pedidoPrestashop = await servicio.CargarPedidoAsync(urlPedido);
                // Nesto#340: la búsqueda por NIF y el nº de pedido Nesto van por la API (sin EF),
                // patrón de CanalExternoPedidosAmazon/Miravia
                pedidoPrestashop.PedidoNestoId = await BuscarPedidoNestoIdAsync(pedidoPrestashop).ConfigureAwait(false);
                Interfaces.ClientePorTelefono cliente = await BuscarClienteAsync(pedidoPrestashop.Direccion.Element("dni")?.Value).ConfigureAwait(false);
                PedidoCanalExterno pedidoExterno = TransformarPedido(pedidoPrestashop, cliente);
                pedidoExterno.Observaciones = "Phone:";
                pedidoExterno.Observaciones += !string.IsNullOrEmpty(pedidoExterno.TelefonoFijo) ? " " + pedidoExterno.TelefonoFijo : "";
                pedidoExterno.Observaciones += !string.IsNullOrEmpty(pedidoExterno.TelefonoMovil) ? " " + pedidoExterno.TelefonoMovil : "";
                pedidoExterno.Observaciones += " " + pedidoExterno.PedidoCanalId;
                listaNesto.Add(pedidoExterno);
            }

            return listaNesto;
        }

        // Cómo se cobra cada forma de pago de la tienda online, en una sola tabla: la forma y los
        // plazos del pedido y la cuenta contable del prepago (null = no se prepaga; el
        // contrareembolso se cobra al entregar). Antes esto vivía en dos sitios (un if/else para la
        // forma de pago y un diccionario para la cuenta), así que una etiqueta nueva de Prestashop
        // había que darla de alta dos veces: si solo se daba en uno, el pedido entraba sin prepago
        // y sin que saltase nada.
        internal sealed class CobroTiendaOnline
        {
            public string FormaPago { get; set; }
            public string PlazosPago { get; set; }
            public string CuentaPrepago { get; set; }
        }

        private static readonly Dictionary<string, CobroTiendaOnline> CobrosTiendaOnline = new()
        {
            { FORMA_PAGO_CONTRAREEMBOLSO,           new CobroTiendaOnline { FormaPago = "EFC", PlazosPago = "CONTADO", CuentaPrepago = null } },
            { FORMA_PAGO_CONTRAREEMBOLSO_COMISION,  new CobroTiendaOnline { FormaPago = "EFC", PlazosPago = "CONTADO", CuentaPrepago = null } },
            { FORMA_PAGO_CONTRAREEMBOLSO_INGLES,    new CobroTiendaOnline { FormaPago = "EFC", PlazosPago = "CONTADO", CuentaPrepago = null } },
            { FORMA_PAGO_PAYPAL,                    new CobroTiendaOnline { FormaPago = "TAR", PlazosPago = "PRE", CuentaPrepago = "57200020" } },
            { FORMA_PAGO_REDSYS,                    new CobroTiendaOnline { FormaPago = "TAR", PlazosPago = "PRE", CuentaPrepago = "57200013" } },
            { FORMA_PAGO_BIZUM,                     new CobroTiendaOnline { FormaPago = "TAR", PlazosPago = "PRE", CuentaPrepago = "57200013" } },
            { FORMA_PAGO_BIZUM_IPN,                 new CobroTiendaOnline { FormaPago = "TAR", PlazosPago = "PRE", CuentaPrepago = "57200013" } },
            { FORMA_PAGO_GOOGLE_PAY,                new CobroTiendaOnline { FormaPago = "TAR", PlazosPago = "PRE", CuentaPrepago = "57200013" } },
            { FORMA_PAGO_APPLE_PAY,                 new CobroTiendaOnline { FormaPago = "TAR", PlazosPago = "PRE", CuentaPrepago = "57200013" } },
            { FORMA_PAGO_AMAZON_PAY,                new CobroTiendaOnline { FormaPago = "TRN", PlazosPago = "PRE", CuentaPrepago = "57200013" } },
            { FORMA_PAGO_APLAZAME,                  new CobroTiendaOnline { FormaPago = "TRN", PlazosPago = "PRE", CuentaPrepago = "57200013" } },
            { FORMA_PAGO_MIRAVIA,                   new CobroTiendaOnline { FormaPago = "TRN", PlazosPago = "PRE", CuentaPrepago = "57200013" } },
            { FORMA_PAGO_STRIPE_TARJETA,            new CobroTiendaOnline { FormaPago = "TAR", PlazosPago = "PRE", CuentaPrepago = "57200013" } },
            { FORMA_PAGO_STRIPE_KLARNA,             new CobroTiendaOnline { FormaPago = "TAR", PlazosPago = "PRE", CuentaPrepago = "57200013" } },
            { FORMA_PAGO_STRIPE_LINK,               new CobroTiendaOnline { FormaPago = "TAR", PlazosPago = "PRE", CuentaPrepago = "57200013" } },
            { FORMA_PAGO_TRANSFERENCIA,             new CobroTiendaOnline { FormaPago = "TRN", PlazosPago = "PRE", CuentaPrepago = null } },
            { FORMA_PAGO_TRANSFERENCIA_INGLES,      new CobroTiendaOnline { FormaPago = "TRN", PlazosPago = "PRE", CuentaPrepago = null } },
        };

        // Forma de pago desconocida: transferencia previa y sin prepago, como se ha hecho siempre.
        private static readonly CobroTiendaOnline COBRO_DESCONOCIDO =
            new() { FormaPago = "TRN", PlazosPago = "PRE", CuentaPrepago = null };

        /// <summary>
        /// Carlos 10/12/26: la fecha de cobro del prepago de un pedido de la tienda es el día del pedido (sin hora). Sin fecha de
        /// pedido, sin fecha de cobro (la API contabiliza entonces con la de la factura, como antes); nunca posterior a hoy (la API
        /// lo rechaza con 400).
        /// </summary>
        internal static DateTime? FechaCobroDelPedido(DateTime? fechaPedido, DateTime hoy)
        {
            if (!fechaPedido.HasValue || fechaPedido.Value == default)
            {
                return null;
            }
            return fechaPedido.Value.Date > hoy.Date ? hoy.Date : fechaPedido.Value.Date;
        }

        internal static CobroTiendaOnline ResolverCobro(string formaPagoPrestashop)
        {
            return formaPagoPrestashop != null && CobrosTiendaOnline.TryGetValue(formaPagoPrestashop.Trim(), out CobroTiendaOnline cobro)
                ? cobro
                : COBRO_DESCONOCIDO;
        }

        internal PedidoCanalExterno TransformarPedido(PedidoPrestashop pedidoEntrada, Interfaces.ClientePorTelefono cliente)
        {
            PedidoCanalExterno pedidoExterno = new();
            PedidoVentaDTO pedidoSalida = new()
            {
                empresa = EMPRESA_DEFECTO,
                origen = EMPRESA_DEFECTO
            };
            pedidoSalida.cliente = cliente.Cliente;
            pedidoSalida.contacto = cliente.ContactoDefecto;
            pedidoSalida.contactoCobro = cliente.ContactoCobro;
            pedidoSalida.vendedor = cliente.Vendedor;
            pedidoSalida.comentarioPicking = cliente.ComentarioPicking;

            pedidoSalida.iva = cliente.Iva;
            pedidoSalida.comentarios = pedidoEntrada.Pedido.Element("reference").Value + " \r\n";
            pedidoSalida.comentarios += pedidoEntrada.Direccion.Element("firstname").Value.ToString().ToUpper() + " ";
            pedidoSalida.comentarios += pedidoEntrada.Direccion.Element("lastname").Value.ToString().ToUpper() + "\r\n";
            pedidoSalida.comentarios += pedidoEntrada.Cliente.Element("email")?.Value.ToString() + "\r\n";
            pedidoSalida.comentarios += pedidoEntrada.Direccion.Element("address1")?.Value.ToString().ToUpper() + "\r\n";
            // NestoAPI#878: address2 y company, compuestos como en la API, en UNA línea «DIRECCIÓN 2: …» (la API la lee de forma tolerante)
            Direccion2PedidoTiendaResultado direccion2 = Direccion2PedidoTienda.Componer(
                pedidoEntrada.Direccion.Element("address2")?.Value, pedidoEntrada.Direccion.Element("company")?.Value);
            string lineaDireccion2 = Direccion2PedidoTienda.LineaComentario(direccion2.Direccion2);
            pedidoSalida.comentarios += lineaDireccion2 != null ? lineaDireccion2 + "\r\n" : "";
            pedidoSalida.comentarios += pedidoEntrada.Direccion.Element("postcode")?.Value.ToString().ToUpper() + " ";
            pedidoSalida.comentarios += pedidoEntrada.Direccion.Element("city")?.Value.ToString().ToUpper() + "\r\n";

            pedidoSalida.comentarios += pedidoEntrada.Direccion.Element("phone")?.Value != "" ? "Tel.: " + pedidoEntrada.Direccion.Element("phone")?.Value.ToString().ToUpper() + "\r\n" : "";
            pedidoSalida.comentarios += pedidoEntrada.Direccion.Element("phone_mobile")?.Value != "" ? "Móvil: " + pedidoEntrada.Direccion.Element("phone_mobile")?.Value.ToString().ToUpper() + "\r\n" : "";
            if (pedidoEntrada.PedidoNestoId != 0)
            {
                pedidoSalida.comentarios += "N/ Pedido: " + pedidoEntrada.PedidoNestoId + "\r\n";
            }
            decimal totalPagado = Math.Round(Convert.ToDecimal(pedidoEntrada.Pedido.Element("total_paid")?.Value) / 1000000, 4);
            pedidoSalida.comentarios += "TOTAL PEDIDO: " + totalPagado.ToString("c");

            pedidoSalida.fecha = Convert.ToDateTime(pedidoEntrada.Pedido.Element("date_add")?.Value);

            string formaPago = pedidoEntrada.Pedido.Element("payment")?.Value;
            decimal totalPedido = Math.Round(Convert.ToDecimal(pedidoEntrada.Pedido.Element("total_products_wt")?.Value) / 1000000, 4);

            // Aquí iban los totales

            CobroTiendaOnline cobro = ResolverCobro(formaPago);
            pedidoSalida.formaPago = cobro.FormaPago;
            pedidoSalida.plazosPago = cobro.PlazosPago;

            if (formaPago == FORMA_PAGO_MIRAVIA)
            {
                formaVenta = "BLT";
            }

            pedidoSalida.ruta = "00";
            pedidoSalida.serie = Tienda.Serie;
            pedidoSalida.periodoFacturacion = "NRM";
            pedidoSalida.servirJunto = true;
            pedidoSalida.modoServicio = ModosServicio.TODO_JUNTO; // NestoAPI#482: un pedido de marketplace sale de una vez; sin modo la API lo pondría en el 3

            pedidoSalida.Usuario = configuracion.usuario;


            // aquí iban las líneas


            pedidoExterno.Pedido = pedidoSalida;
            pedidoExterno.PedidoCanalId = pedidoEntrada.Pedido.Element("reference").Value;
            pedidoExterno.PedidoNestoId = pedidoEntrada.PedidoNestoId;
            pedidoExterno.Nombre = pedidoEntrada.Direccion.Element("firstname").Value.ToString().ToUpper() + " ";
            pedidoExterno.Nombre += pedidoEntrada.Direccion.Element("lastname").Value.ToString().ToUpper();
            pedidoExterno.Direccion = pedidoEntrada.Direccion.Element("address1")?.Value.ToString().ToUpper();
            // NestoAPI#878: la calle va sola; la Dirección 2 se añade al crear la etiqueta (DireccionEnvioPedidoExterno.Componer)
            pedidoExterno.Direccion2 = direccion2.Direccion2;
            pedidoExterno.CodigoPostal = pedidoEntrada.Direccion.Element("postcode")?.Value.ToString().ToUpper();
            pedidoExterno.Poblacion = pedidoEntrada.Direccion.Element("city")?.Value.ToString().ToUpper();
            pedidoExterno.TelefonoFijo = pedidoEntrada.Direccion.Element("phone")?.Value.ToString().ToUpper();
            pedidoExterno.TelefonoMovil = pedidoEntrada.Direccion.Element("phone_mobile")?.Value.ToString().ToUpper();
            pedidoExterno.CorreoElectronico = pedidoEntrada.Cliente.Element("email")?.Value.ToString();
            pedidoExterno.PaisISO = pedidoEntrada.Pais.Element("iso_code")?.Value.ToString();
            if (pedidoEntrada.Provincia != null)
            {
                pedidoExterno.Provincia = pedidoEntrada.Provincia.Element("name")?.Value.ToString().ToUpper();
            }
            else
            {
                pedidoExterno.Provincia = string.Empty;
            }
            pedidoExterno.Almacen = Constantes.Almacenes.ALMACEN_CENTRAL;

            if (cobro.CuentaPrepago != null)
            {
                PrepagoDTO prepago = new()
                {
                    Importe = totalPagado != 0 ? totalPagado : pedidoSalida.Total,
                    CuentaContable = cobro.CuentaPrepago,
                    ConceptoAdicional = $"{Tienda.ConceptoPrepago} {formaPago}",
                    // Carlos 10/12/26 (cuadre de banco): el día real del cobro es el del pedido de la tienda (date_add), que es la
                    // fecha con la que entra en PayPal o en el TPV. Sin ella, el cobro se contabilizaba con la fecha de la FACTURA
                    // (NestoAPI#860) y aparecía en el banco de 1 a 5 días antes que en contabilidad.
                    FechaCobro = FechaCobroDelPedido(pedidoSalida.fecha, DateTime.Today),
                    // Medida 3 de los prepagos (NestoAPI, 01/12/26): es lo que hay en el banco; la API no deja tocarlo ni quitarlo
                    Origen = PrepagoDTO.ORIGEN_CANAL_EXTERNO
                };

                if (prepago.ConceptoAdicional.Length > 50)
                {
                    prepago.ConceptoAdicional = prepago.ConceptoAdicional[..50];
                }

                pedidoExterno.Pedido.Prepagos.Add(prepago);
            }

            return pedidoExterno;
        }
        // Nesto#340: el nº de pedido Nesto (la referencia del canal al principio de Comentarios)
        // va por GET api/PedidosVenta/PorReferenciaCanal; antes lo resolvía PrestashopService con
        // EF. API caída → 0, igual que cuando no hay coincidencias.
        private async Task<int> BuscarPedidoNestoIdAsync(PedidoPrestashop pedidoPrestashop)
        {
            try
            {
                string referencia = pedidoPrestashop.Pedido.Element("reference")?.Value;
                return await clientesLookup.BuscarPedidoPorReferenciaCanalAsync(referencia).ConfigureAwait(false);
            }
            catch (Exception)
            {
                return 0;
            }
        }

        // Nesto#340: la búsqueda por NIF va por GET api/Clientes/PorNif (el servidor aplica el
        // exacto-y-si-no-Contains sobre principales activos, como el EF viejo). Si la API falla,
        // el pedido sale con el cliente genérico de la tienda online, igual que sin coincidencias.
        private async Task<Interfaces.ClientePorTelefono> BuscarClienteAsync(string dniCliente)
        {
            Interfaces.ClientePorTelefono CLIENTE_TIENDA_ONLINE = new()
            {
                Cliente = "31517",
                Contacto = "0",
                ContactoDefecto = "0",
                ContactoCobro = "0",
                Vendedor = "NV",
                Iva = "G21"
            };

            dniCliente = LimpiarDni(dniCliente);
            if (dniCliente == null || dniCliente.Trim() == "")
            {
                return CLIENTE_TIENDA_ONLINE;
            }

            try
            {
                var encontrados = await clientesLookup.BuscarClientesPorNifAsync(dniCliente).ConfigureAwait(false);
                if (encontrados.Count > 0)
                {
                    return encontrados[0];
                }
            }
            catch (Exception)
            {
                // API caída: mejor el cliente genérico que tumbar la carga de pedidos
            }

            return CLIENTE_TIENDA_ONLINE;
        }

        public string LimpiarDni(string dniCliente)
        {
            if (dniCliente == null)
            {
                return "";
            }
            dniCliente = dniCliente.Trim();
            dniCliente = Regex.Replace(dniCliente, @"[^0-9A-Za-z]", "", RegexOptions.None);
            dniCliente = dniCliente.TrimStart('0');
            return dniCliente;
        }

        public async Task<PedidoCanalExterno> GetPedido(string Id)
        {
            throw new NotImplementedException();
        }

        public async Task<bool> EjecutarTrasCrearPedido(PedidoCanalExterno pedido)
        {
            bool cambiado = await servicio.CambiarEstadoPedidoAsync(pedido.PedidoCanalId, 3, true); //Preparación en curso
            _ = await AvisarCuponYaGastadoAsync(pedido);
            return cambiado;
        }

        /// <summary>
        /// Nesto#518 (NestoAPI#614): el pedido ha entrado con un cupón que en Nesto ya estaba usado o anulado (lo ha gastado en los
        /// dos sitios). Se le dice a NestoAPI con el pedido para que avise a Administración. Con una API que todavía no lo tenga
        /// (404), queda solo el aviso de los comentarios del pedido. Nunca lanza.
        /// </summary>
        internal async Task<bool> AvisarCuponYaGastadoAsync(PedidoCanalExterno pedido)
        {
            if (cupones == null || pedido?.PedidoCanalId == null || pedido.PedidoNestoId == 0
                || !cuponesParaAvisar.TryGetValue(pedido.PedidoCanalId, out (string Codigo, decimal ImporteConIva) pendiente))
            {
                return false;
            }
            _ = cuponesParaAvisar.Remove(pedido.PedidoCanalId);
            try
            {
                return await cupones.AvisarUsoEnTienda(pendiente.Codigo, new UsoCuponTiendaDTO
                {
                    Empresa = pedido.Pedido?.empresa?.Trim(),
                    Pedido = pedido.PedidoNestoId,
                    Canal = "PrestaShop",
                    PedidoCanal = pedido.PedidoCanalId,
                    ImporteDescontado = Math.Round(pendiente.ImporteConIva, 2, MidpointRounding.AwayFromZero)
                });
            }
            catch (Exception)
            {
                return false;
            }
        }

        public async Task<string> ConfirmarPedido(PedidoCanalExterno pedido)
        {
            DatosEnvioConfirmarPrestashop datosEnvio = LeerDatosEnvio(pedido, Tienda.UsaTransportistaDeNestoAPI);
            string resultado;
            if (await servicio.ConfirmarPedidoAsync(pedido.PedidoCanalId, datosEnvio.AgenciaId, datosEnvio.NumeroSeguimiento, true))
            {
                resultado = $"Se ha añadido el número de seguimiento {datosEnvio.NumeroSeguimiento} al pedido {pedido.PedidoCanalId}";
                if (await servicio.CambiarEstadoPedidoAsync(pedido.PedidoCanalId, 4, false))
                {
                    resultado += " y se ha pasado a estado Enviado.";
                }
                else
                {
                    resultado += " pero NO se ha podido pasar a estado Enviado.";
                }
            }
            else
            {
                // 22/09/26: antes era un texto en el diálogo que no llegaba a ELMAH.
                string transportista = datosEnvio.AgenciaId ?? "el que ya tenía el pedido";
                throw new InvalidOperationException($"La tienda {Tienda.Nombre} no ha aceptado el seguimiento {datosEnvio.NumeroSeguimiento} (transportista {transportista}) para el pedido {pedido.PedidoCanalId}.");
            }
            return resultado;
        }

        // 22/09/26 (CTT): la agencia está AUTOCONTENIDA en el servidor. NestoAPI declara por agencia el
        // transportista de Prestashop y el tracking ya hecho (RegistroSeguimientoAgencias, NestoAPI#417) y
        // los manda en cada envío. Aquí NO se reconoce ninguna agencia por el enlace: si faltan los datos
        // se dice qué agencia y qué envío son, para darla de alta en el servidor, y el error va a ELMAH.
        // Nesto#520: esos transportistas son los de la tienda de Nueva Visión. En otra tienda
        // (exigirTransportista = false) no se pide ni se manda: AgenciaId = null y la tienda conserva el
        // transportista que ya tenía el pedido; solo se añade el seguimiento.
        internal static DatosEnvioConfirmarPrestashop LeerDatosEnvio(PedidoCanalExterno pedido, bool exigirTransportista = true)
        {
            var envio = pedido?.UltimoEnvio;
            if (envio == null)
            {
                throw new InvalidOperationException("El pedido no tiene ningún envío tramitado que confirmar en la tienda.");
            }
            if (exigirTransportista && string.IsNullOrWhiteSpace(envio.TransportistaPrestashop))
            {
                throw new InvalidOperationException(
                    $"La agencia «{envio.AgenciaNombre}» del envío {envio.Numero} no declara transportista de Prestashop en NestoAPI " +
                    "(RegistroSeguimientoAgencias.TransportistaPrestashop). Hay que darla de alta en el servidor: Nesto no conoce agencias.");
            }
            string tracking = !string.IsNullOrWhiteSpace(envio.TrackingPrestashop) ? envio.TrackingPrestashop : envio.NumeroSeguimiento;
            if (string.IsNullOrWhiteSpace(tracking))
            {
                throw new InvalidOperationException($"El envío {envio.Numero} ({envio.AgenciaNombre}) no tiene seguimiento que mandar a la tienda.");
            }
            return new DatosEnvioConfirmarPrestashop { AgenciaId = exigirTransportista ? envio.TransportistaPrestashop : null, NumeroSeguimiento = tracking };
        }

        public async Task<ICollection<LineaPedidoVentaDTO>> GetLineas(PedidoCanalExterno pedido)
        {
            PedidoPrestashop pedidoEntrada = await servicio.CargarPedidoPorReferenciaAsync(pedido.PedidoCanalId);
            await LeerReglasCarritoAsync(pedidoEntrada);
            return await AnadirLineasAsync(pedido, pedidoEntrada);
        }

        /// <summary>
        /// Nesto#533: solo en la tienda con cheques y si el pedido lleva descuento. Si falla (p. ej. la clave del
        /// webservice sin permiso en order_cart_rules), no se tumba la importación: se apunta para avisar.
        /// </summary>
        private async Task LeerReglasCarritoAsync(PedidoPrestashop pedidoEntrada)
        {
            if ((!Tienda.CanjeaChequesRegalo && !Tienda.CanjeaCupones) || ChequeRegaloPrestashop.LeerImporte(pedidoEntrada.Pedido.Element("total_discounts_tax_incl")?.Value) == 0)
            {
                return;
            }
            try
            {
                pedidoEntrada.ReglasCarrito = await servicio.LeerReglasCarritoAsync(pedidoEntrada.Pedido.Element("id")?.Value);
            }
            catch (Exception ex)
            {
                pedidoEntrada.ErrorReglasCarrito = ex.Message;
            }
        }

        /// <summary>Las líneas del pedido de la tienda (productos, portes, embalaje y cupones), ya leído.</summary>
        internal async Task<ICollection<LineaPedidoVentaDTO>> AnadirLineasAsync(PedidoCanalExterno pedido, PedidoPrestashop pedidoEntrada)
        {
            PedidoVentaDTO pedidoSalida = pedido.Pedido;
            // añadir líneas
            var listaLineasXML = pedidoEntrada.Pedido.Element("associations").Element("order_rows").Elements();
            var avisosIva = new List<string>();
            // NestoAPI#877: las líneas de producto con los precios de la tienda, para ReglaOfertasYClubTienda
            var productosTienda = new List<(LineaPedidoVentaDTO Linea, LineaProductoTienda Tienda)>();
            foreach (var linea in listaLineasXML)
            {
                decimal porcentajeIva;
                decimal importeSinIva = Convert.ToDecimal(linea.Element("unit_price_tax_excl").Value) / 1000000;
                decimal importeConIva = Convert.ToDecimal(linea.Element("unit_price_tax_incl").Value) / 1000000;

                if (Convert.ToDecimal(linea.Element("unit_price_tax_excl").Value) != 0)
                {
                    porcentajeIva = Math.Round((importeConIva / importeSinIva) - 1, 2);
                }
                else
                {
                    porcentajeIva = 0;
                }

                string productoRef = linea.Element("product_reference").Value;
                byte tipoLineaProducto = EsCuentaContable(productoRef) ? (byte)2 : (byte)1;
                // NestoAPI#583: en las líneas de producto manda la ficha (los cursos son EX y llegan al 0 %).
                string tipoIva;
                if (tipoLineaProducto == 1)
                {
                    string ivaFicha = await clientesLookup.LeerIvaProductoAsync(pedidoSalida.empresa, productoRef);
                    DecisionIva decision = DecidirIvaLinea(productoRef, ivaFicha, porcentajeIva, importeSinIva);
                    tipoIva = decision.TipoIva;
                    if (decision.Aviso != null)
                    {
                        avisosIva.Add(decision.Aviso);
                    }
                }
                else
                {
                    tipoIva = TipoIvaPorPrecio(porcentajeIva, importeSinIva, importeConIva);
                }

                LineaPedidoVentaDTO lineaNesto = new()
                {
                    Pedido = pedidoSalida,
                    almacen = "ALG",
                    AplicarDescuento = false,
                    Cantidad = short.Parse(linea.Element("product_quantity").Value),
                    delegacion = "ALG",
                    formaVenta = formaVenta,
                    estado = 1,
                    fechaEntrega = DateTime.Today,
                    iva = tipoIva,
                    PrecioUnitario = Math.Round(Convert.ToDecimal(linea.Element("unit_price_tax_incl").Value) / 1000000, 4),
                    Producto = productoRef,
                    texto = linea.Element("product_name").Value.ToUpper(),
                    tipoLinea = tipoLineaProducto,
                    vistoBueno = true,
                    Usuario = configuracion.usuario
                };

                if (pedidoSalida.iva != null)
                {
                    lineaNesto.PrecioUnitario = Math.Round(lineaNesto.PrecioUnitario / (1 + porcentajeIva), 4);
                    //lineaNesto.BaseImponible = lineaNesto.precio * lineaNesto.cantidad;
                    lineaNesto.PorcentajeIva = porcentajeIva;
                }

                pedidoSalida.Lineas.Add(lineaNesto);
                if (tipoLineaProducto == 1)
                {
                    productosTienda.Add((lineaNesto, new LineaProductoTienda
                    {
                        Indice = productosTienda.Count,
                        Producto = productoRef,
                        Cantidad = lineaNesto.Cantidad,
                        PrecioSinIva = importeSinIva,
                        PrecioConIva = importeConIva
                    }));
                }
            }

            if (avisosIva.Any())
            {
                string textoAvisos = string.Join(Environment.NewLine, avisosIva);
                pedidoSalida.comentarios = string.IsNullOrWhiteSpace(pedidoSalida.comentarios)
                    ? textoAvisos
                    : pedidoSalida.comentarios + Environment.NewLine + textoAvisos;
            }

            // Añadir portes
            LineaPedidoVentaDTO lineaPortes = null;
            if (Convert.ToDecimal(pedidoEntrada.Pedido.Element("total_shipping_tax_incl").Value) != 0)
            {
                decimal totalPortes = Math.Round(Convert.ToDecimal(pedidoEntrada.Pedido.Element("total_shipping_tax_incl")?.Value) / 1000000, 4);
                lineaPortes = new()
                {
                    almacen = "ALG",
                    AplicarDescuento = false,
                    Cantidad = 1,
                    delegacion = "ALG",
                    formaVenta = formaVenta,
                    estado = 1,
                    fechaEntrega = DateTime.Today,
                    iva = "G21",
                    PrecioUnitario = totalPortes,
                    Producto = "62400003",
                    texto = "GASTOS DE TRANSPORTE",
                    tipoLinea = 2, // cuenta contable
                    Usuario = configuracion.usuario
                };

                if (pedidoSalida.iva != null)
                {
                    lineaPortes.PrecioUnitario /= 1.21M;
                    lineaPortes.PorcentajeIva = .21M;
                }

                pedidoSalida.Lineas.Add(lineaPortes);
            }

            // Añadir embalaje
            if (Convert.ToDecimal(pedidoEntrada.Pedido.Element("total_wrapping_tax_incl").Value) != 0)
            {
                decimal totalEmbalaje = Math.Round(Convert.ToDecimal(pedidoEntrada.Pedido.Element("total_wrapping_tax_incl")?.Value) / 1000000, 4);
                LineaPedidoVentaDTO lineaEmbalaje = new()
                {
                    almacen = "ALG",
                    AplicarDescuento = false,
                    Cantidad = 1,
                    delegacion = "ALG",
                    formaVenta = formaVenta,
                    estado = 1,
                    fechaEntrega = DateTime.Today,
                    iva = "G21",
                    PrecioUnitario = totalEmbalaje,
                    Producto = "62700020",
                    texto = "EMBALAJE DE REGALO",
                    tipoLinea = 2, // cuenta contable
                    Usuario = configuracion.usuario
                };

                if (pedidoSalida.iva != null)
                {
                    lineaEmbalaje.PrecioUnitario /= 1.21M;
                    lineaEmbalaje.PorcentajeIva = .21M;
                }

                pedidoSalida.Lineas.Add(lineaEmbalaje);
            }

            // Añadir cupones de descuento (y el cheque regalo, Nesto#533, y el cupón de Nesto, Nesto#518)
            if (Convert.ToDecimal(pedidoEntrada.Pedido.Element("total_discounts_tax_incl").Value) != 0)
            {
                decimal totalDescuentosSinIva = Math.Round(Convert.ToDecimal(pedidoEntrada.Pedido.Element("total_discounts_tax_excl")?.Value) / 1000000, 4);
                decimal totalDescuentosConIva = Math.Round(Convert.ToDecimal(pedidoEntrada.Pedido.Element("total_discounts_tax_incl")?.Value) / 1000000, 4);
                decimal totalProductosSinIva = Math.Round(Convert.ToDecimal(pedidoEntrada.Pedido.Element("total_products")?.Value) / 1000000, 4);

                // NestoAPI#877 y #918: ofertas N+M (OF-{Id}-…) y portes del club (CLUBP_…/CLUBO_…). Sin esos códigos no hace nada.
                // Ganavisiones de la tienda (GANA-{producto}-…, 16/12/26): el regalo como en la plantilla, al precio que vio el cliente
                // en la tienda (novedad 1330); la ficha, para el nombre y para el precio si la línea llega a 0.
                DecisionOfertasYClubTienda ofertasClub = DecidirOfertasYClub(pedidoEntrada, productosTienda.Select(p => p.Tienda));
                Dictionary<string, Interfaces.FichaProductoCanal> fichasRegalos = await LeerFichasRegalosAsync(pedidoSalida.empresa, ofertasClub);
                List<LineaPedidoVentaDTO> regalosGanavisiones = AplicarOfertasYClub(pedidoSalida, productosTienda.Select(p => p.Linea).ToList(), lineaPortes, ofertasClub, fichasRegalos);
                totalDescuentosSinIva -= ofertasClub.DescuentoSinIva;
                totalDescuentosConIva -= ofertasClub.DescuentoConIva;
                if (ReglaOfertasYClubTienda.SoloQuedaRedondeo(ofertasClub, totalDescuentosSinIva, totalDescuentosConIva))
                {
                    // Lo que queda es el redondeo de PHP entre las filas y el total (club Oro: 4,24 en la fila y 4,23 en el total):
                    // no es otro descuento, no se mete un TiCKET de 1 céntimo
                    totalDescuentosSinIva = 0;
                    totalDescuentosConIva = 0;
                }

                DecisionChequeRegaloPrestashop cheque = await DecidirChequeRegaloAsync(pedidoSalida, pedidoEntrada);
                totalDescuentosSinIva -= cheque.DescuentoSinIva;
                totalDescuentosConIva -= cheque.DescuentoConIva;
                DecisionCuponPrestashop cupon = await DecidirCuponAsync(pedidoSalida, pedidoEntrada);
                totalDescuentosSinIva -= cupon.DescuentoSinIva;
                totalDescuentosConIva -= cupon.DescuentoConIva;
                if (cupon.CodigoParaAvisar != null && !string.IsNullOrWhiteSpace(pedido?.PedidoCanalId))
                {
                    cuponesParaAvisar[pedido.PedidoCanalId] = (cupon.CodigoParaAvisar, cupon.DescuentoConIva);
                }
                // El resto (otros cupones) se reparte como siempre, sin la línea del cheque delante: es de tipo producto
                // y con su −50 descuadraría la detección del porcentaje
                if (Math.Round(totalDescuentosConIva, 2, MidpointRounding.AwayFromZero) != 0)
                {
                    string avisoRegalo = AplicarDescuentoCupon(pedidoSalida.Lineas, totalDescuentosSinIva, totalProductosSinIva, totalDescuentosConIva, formaVenta, pedidoSalida.iva, configuracion.usuario,
                        regalosGanavisiones, ofertasClub.Ganavisiones.Sum(g => g.ValorSinIva));
                    AnadirAviso(pedidoSalida, avisoRegalo);
                }
                if (cheque.Linea != null)
                {
                    pedidoSalida.Lineas.Add(cheque.Linea);
                }
                AnadirAviso(pedidoSalida, cheque.Aviso);
                if (cupon.Linea != null)
                {
                    pedidoSalida.Lineas.Add(cupon.Linea);
                }
                AnadirAviso(pedidoSalida, cupon.Aviso);
            }

            return pedidoSalida.Lineas;

        }

        private static void AnadirAviso(PedidoVentaDTO pedido, string aviso)
        {
            if (string.IsNullOrWhiteSpace(aviso))
            {
                return;
            }
            pedido.comentarios = string.IsNullOrWhiteSpace(pedido.comentarios) ? aviso : pedido.comentarios + Environment.NewLine + aviso;
        }

        /// <summary>
        /// NestoAPI#877 y #918: la decisión de <see cref="ReglaOfertasYClubTienda"/> con las reglas de carrito ya leídas y los portes del
        /// pedido. Sin reglas leídas (no hay descuento, la tienda no las lee o no se han podido leer), nada.
        /// </summary>
        internal static DecisionOfertasYClubTienda DecidirOfertasYClub(PedidoPrestashop pedidoEntrada, IEnumerable<LineaProductoTienda> productos)
        {
            if (pedidoEntrada?.ReglasCarrito == null)
            {
                return DecisionOfertasYClubTienda.Ninguna;
            }
            decimal portesConIva = Math.Round(Convert.ToDecimal(pedidoEntrada.Pedido.Element("total_shipping_tax_incl")?.Value) / 1000000, 4);
            // Sin total_shipping_tax_incl no hay línea de portes: tampoco nada que condonar
            decimal portesSinIva = portesConIva == 0 ? 0
                : Math.Round(Convert.ToDecimal(pedidoEntrada.Pedido.Element("total_shipping_tax_excl")?.Value) / 1000000, 4);
            // Contra reembolso con comisión (módulo codfee): la comisión va dentro de total_shipping y el club no la condona
            bool conComision = string.Equals(pedidoEntrada.Pedido.Element("module")?.Value?.Trim(), MODULO_CONTRAREEMBOLSO_COMISION, StringComparison.OrdinalIgnoreCase)
                || string.Equals(pedidoEntrada.Pedido.Element("payment")?.Value?.Trim(), FORMA_PAGO_CONTRAREEMBOLSO_COMISION, StringComparison.OrdinalIgnoreCase);
            return ReglaOfertasYClubTienda.Decidir(productos, pedidoEntrada.ReglasCarrito, portesSinIva, portesConIva,
                conComision ? COMISION_CONTRAREEMBOLSO_SIN_IVA : 0, conComision ? COMISION_CONTRAREEMBOLSO_CON_IVA : 0);
        }

        /// <summary>La ficha de cada producto regalado por Ganavisiones (para el nombre, y el precio si la línea de la tienda llega a 0); los que no se leen no están.</summary>
        private async Task<Dictionary<string, Interfaces.FichaProductoCanal>> LeerFichasRegalosAsync(string empresa, DecisionOfertasYClubTienda decision)
        {
            var fichas = new Dictionary<string, Interfaces.FichaProductoCanal>(StringComparer.OrdinalIgnoreCase);
            foreach (string producto in decision.Ganavisiones.Select(g => g.Producto?.Trim()).Where(p => !string.IsNullOrEmpty(p)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                Interfaces.FichaProductoCanal ficha = await clientesLookup.LeerFichaProductoAsync(empresa, producto);
                if (ficha != null)
                {
                    fichas[producto] = ficha;
                }
            }
            return fichas;
        }

        /// <summary>
        /// Aplica lo que dice <see cref="ReglaOfertasYClubTienda"/>: los regalos de Ganavisiones (<see cref="PasarUnidadesARegaloGanavision"/>),
        /// las unidades de regalo de cada N+M con la forma de la plantilla de venta (<see cref="PasarUnidadesARegalo"/>), la condonación del
        /// club en la línea de portes y los avisos de lo dudoso. Devuelve las líneas de regalo de Ganavisiones (el reparto del resto del
        /// descuento de la tienda no las toca).
        /// </summary>
        internal static List<LineaPedidoVentaDTO> AplicarOfertasYClub(PedidoVentaDTO pedidoSalida, IList<LineaPedidoVentaDTO> productos, LineaPedidoVentaDTO lineaPortes,
            DecisionOfertasYClubTienda decision, IDictionary<string, Interfaces.FichaProductoCanal> fichas = null)
        {
            var regalosGanavisiones = new List<LineaPedidoVentaDTO>();
            if (decision == null || !decision.HayAlgo)
            {
                return regalosGanavisiones;
            }
            // Primero los Ganavisiones (la regla ya ha dejado a las N+M las unidades que quedan): pago + oferta + Ganavisión = la línea
            foreach (RegaloGanavisionTienda regalo in decision.Ganavisiones)
            {
                Interfaces.FichaProductoCanal ficha = null;
                _ = fichas != null && regalo.Producto != null && fichas.TryGetValue(regalo.Producto.Trim(), out ficha);
                regalosGanavisiones.Add(PasarUnidadesARegaloGanavision(pedidoSalida.Lineas, productos[regalo.Indice], regalo.Unidades, ficha));
            }
            if (decision.Regalos.Any())
            {
                int siguienteOferta = pedidoSalida.Lineas.Where(l => l.oferta.HasValue).Select(l => l.oferta.Value).DefaultIfEmpty(0).Max() + 1;
                foreach (RegaloOfertaTienda regalo in decision.Regalos)
                {
                    PasarUnidadesARegalo(pedidoSalida.Lineas, productos[regalo.Indice], regalo.Unidades, siguienteOferta++);
                }
            }
            if (decision.Portes != null)
            {
                // La regla solo condona si el pedido lleva portes, que es cuando existe la línea
                lineaPortes.DescuentoLinea = decision.Portes.Porcentaje;
                lineaPortes.texto = ReglaOfertasYClubTienda.TextoPortes(decision.Portes);
            }
            foreach (string aviso in decision.Avisos)
            {
                AnadirAviso(pedidoSalida, aviso);
            }
            return regalosGanavisiones;
        }

        /// <summary>
        /// El regalo de Ganavisiones IGUAL que lo guarda la plantilla de venta de Nesto (PlantillaVentaState, «Añadir líneas de regalos») y
        /// el carrito de TNV (ConstructorPedidoCliente.ConstruirRegalo de la API): línea de producto APARTE con esas unidades, 100 % de
        /// descuento de línea, DescuentoProducto 0, sin Aplicar Dto, sin oferta y «NOMBRE (BONIFICADO)» recortado a 50. El precio, el
        /// que el cliente vio en la tienda (novedad 1330, Carlos 17/12/26: «si hay factura al cliente, el precio que tiene que salir es el
        /// que vio en la tienda»): el de la línea de la tienda, público o profesional según el cliente y en la misma base, con o sin IVA,
        /// que las demás líneas del pedido; solo si la línea llega a 0, el PVP de la ficha. Es lo que ValidadorGanavisiones reconoce (BaseImponible 0, sin oferta). Almacén,
        /// delegación, forma de venta, fecha, IVA, usuario y visto bueno, los de la línea de la tienda. Si son todas las unidades, la línea
        /// entera pasa a regalo.
        /// </summary>
        internal static LineaPedidoVentaDTO PasarUnidadesARegaloGanavision(ICollection<LineaPedidoVentaDTO> lineas, LineaPedidoVentaDTO linea, int unidades,
            Interfaces.FichaProductoCanal ficha)
        {
            LineaPedidoVentaDTO regalo;
            if (unidades >= linea.Cantidad)
            {
                regalo = linea;
            }
            else
            {
                regalo = linea.ShallowCopy();
                regalo.id = 0;
                regalo.Cantidad = unidades;
                linea.Cantidad -= unidades;
                if (lineas is IList<LineaPedidoVentaDTO> lista)
                {
                    lista.Insert(lista.IndexOf(linea) + 1, regalo);
                }
                else
                {
                    lineas.Add(regalo);
                }
            }
            if (regalo.PrecioUnitario <= 0 && ficha != null && ficha.Precio > 0)
            {
                regalo.PrecioUnitario = ficha.Precio;
            }
            regalo.texto = ReglaGanavisionesTienda.TextoRegalo(string.IsNullOrWhiteSpace(ficha?.Nombre) ? regalo.texto : ficha.Nombre);
            regalo.tipoLinea = 1;
            regalo.DescuentoLinea = 1;
            regalo.DescuentoProducto = 0;
            regalo.AplicarDescuento = false;
            regalo.oferta = null;
            return regalo;
        }

        /// <summary>
        /// Nesto#533: ¿lleva el pedido el cheque regalo (regla NVCHEQUE-*)? Se pregunta a NestoAPI por el cheque del
        /// cliente del pedido para sacar el producto de la campaña (nada a fuego) y para no meter un cheque que ya no
        /// se puede usar; al grabar, NestoAPI vuelve a comprobarlo todo y lo reserva.
        /// </summary>
        internal async Task<DecisionChequeRegaloPrestashop> DecidirChequeRegaloAsync(PedidoVentaDTO pedidoSalida, PedidoPrestashop pedidoEntrada)
        {
            if (!Tienda.CanjeaChequesRegalo)
            {
                return DecisionChequeRegaloPrestashop.Ninguna;
            }
            if (pedidoEntrada.ReglasCarrito == null)
            {
                return new DecisionChequeRegaloPrestashop
                {
                    Aviso = pedidoEntrada.ErrorReglasCarrito == null ? null
                        : $"{ChequeRegaloPrestashop.AVISO}no se han podido leer las reglas de carrito del pedido ({pedidoEntrada.ErrorReglasCarrito}). " +
                          (Tienda.CanjeaCupones
                            ? "Si el descuento es un cheque regalo (NVCHEQUE-…) o un cupón de Nesto (EV-…, MN-…), ha entrado como cupón: revisar a mano."
                            : "Si el descuento es un cheque regalo (NVCHEQUE-…), ha entrado como cupón: revisar a mano.")
                };
            }
            if (!pedidoEntrada.ReglasCarrito.Any(r => ChequeRegaloPrestashop.EsCodigoCheque(r.Codigo)))
            {
                return DecisionChequeRegaloPrestashop.Ninguna;
            }

            ChequeRegaloClienteDTO chequeCliente = null;
            string cliente = pedidoSalida.cliente?.Trim();
            if (chequesRegalo != null && !string.IsNullOrWhiteSpace(cliente) && cliente != ChequeRegaloPrestashop.CLIENTE_TIENDA_ONLINE)
            {
                // Sugerencia 1130 (Laura, 09/11/26): con la fecha del pedido de PrestaShop (date_add, en pedidoSalida.fecha): un
                // pedido hecho con la campaña abierta que se importa cuando ya ha cerrado (fin de semana) mantiene su cheque.
                chequeCliente = await chequesRegalo.LeerDelCliente(pedidoSalida.empresa, cliente, pedidoSalida.fecha);
            }
            return ChequeRegaloPrestashop.Decidir(pedidoEntrada.ReglasCarrito, cliente, chequeCliente,
                (importeConIva, texto) => CrearLineaCupon(importeConIva, texto, formaVenta, pedidoSalida.iva, configuracion.usuario),
                c => CrearLineaCheque(c, pedidoSalida.iva));
        }

        /// <summary>
        /// Nesto#518: ¿lleva el pedido un cupón de Nesto (regla de carrito con código EV-…/MN-…)? Se pregunta a NestoAPI por ese
        /// código para no meter uno que ya no se puede usar; al grabar, NestoAPI vuelve a comprobarlo todo y lo reserva.
        /// </summary>
        internal async Task<DecisionCuponPrestashop> DecidirCuponAsync(PedidoVentaDTO pedidoSalida, PedidoPrestashop pedidoEntrada)
        {
            if (!Tienda.CanjeaCupones)
            {
                return DecisionCuponPrestashop.Ninguna;
            }
            if (pedidoEntrada.ReglasCarrito == null)
            {
                // Si la tienda también canjea cheques, ese aviso ya lo dice por los dos (DecidirChequeRegaloAsync)
                return new DecisionCuponPrestashop
                {
                    Aviso = pedidoEntrada.ErrorReglasCarrito == null || Tienda.CanjeaChequesRegalo ? null
                        : $"{CuponPrestashop.AVISO}no se han podido leer las reglas de carrito del pedido ({pedidoEntrada.ErrorReglasCarrito}). " +
                          "Si el descuento es un cupón de un evento (EV-…) o manual (MN-…), ha entrado como descuento: revisar a mano."
                };
            }
            List<ReglaCarritoPrestashop> reglasCupon = pedidoEntrada.ReglasCarrito.Where(r => CuponPrestashop.EsCodigoCupon(r.Codigo)).ToList();
            if (!reglasCupon.Any())
            {
                return DecisionCuponPrestashop.Ninguna;
            }
            CuponDTO cupon = null;
            if (cupones != null && reglasCupon.Count == 1)
            {
                cupon = await cupones.LeerPorCodigo(reglasCupon[0].Codigo.Trim());
            }
            return CuponPrestashop.Decidir(reglasCupon, pedidoSalida.cliente?.Trim(), cupon,
                (importeConIva, texto) => CrearLineaCupon(importeConIva, texto, formaVenta, pedidoSalida.iva, configuracion.usuario),
                c => CrearLineaCuponNesto(c, pedidoSalida.iva),
                pedidoEntrada.Pedido?.Element("reference")?.Value?.Trim());
        }

        /// <summary>
        /// Nesto#518: la línea del cupón con su código. NestoAPI la normaliza al grabar (producto, cantidad −1, base con el IVA y el
        /// recargo del cliente para que descuente el importe exacto, texto e IVA); aquí va con la base al 21 % para que cuadre.
        /// </summary>
        private LineaPedidoVentaDTO CrearLineaCuponNesto(CuponDTO cupon, string iva)
        {
            LineaPedidoVentaDTO linea = new()
            {
                almacen = "ALG",
                AplicarDescuento = false,
                Cantidad = -1,
                CodigoCupon = cupon.Codigo?.Trim(),
                delegacion = "ALG",
                formaVenta = formaVenta,
                estado = 1,
                fechaEntrega = DateTime.Today,
                iva = "G21",
                PrecioUnitario = ReglasCupon.BaseLinea(cupon.Importe, iva != null),
                Producto = ReglasCupon.ProductoDe(cupon),
                texto = ReglasCupon.TextoLinea(cupon),
                tipoLinea = 1, // producto
                vistoBueno = true,
                Usuario = configuracion.usuario,
                EsFicticio = true
            };
            if (iva != null)
            {
                linea.PorcentajeIva = .21M;
            }
            return linea;
        }

        private LineaPedidoVentaDTO CrearLineaCheque(ChequeRegaloClienteDTO cheque, string iva)
        {
            // NestoAPI la normaliza al grabar (cantidad −1, importe de la campaña, IVA del producto, sin descuentos, texto)
            LineaPedidoVentaDTO linea = new()
            {
                almacen = "ALG",
                AplicarDescuento = false,
                Cantidad = -1,
                delegacion = "ALG",
                formaVenta = formaVenta,
                estado = 1,
                fechaEntrega = DateTime.Today,
                iva = "G21",
                PrecioUnitario = cheque.Importe,
                Producto = cheque.Producto?.Trim(),
                texto = string.IsNullOrWhiteSpace(cheque.TextoLinea) ? "CHEQUE REGALO" : cheque.TextoLinea.Trim(),
                tipoLinea = 1, // producto
                vistoBueno = true,
                Usuario = configuracion.usuario
            };
            if (iva != null)
            {
                linea.PorcentajeIva = .21M;
            }
            return linea;
        }

        /// <summary>Lo de siempre: el tipo de IVA deducido del precio con y sin IVA de la tienda.</summary>
        internal static string TipoIvaPorPrecio(decimal porcentajeIva, decimal importeSinIva, decimal importeConIva)
        {
            if (porcentajeIva == .21M || porcentajeIva == 0 || Math.Round(importeSinIva * 1.21M, 2, MidpointRounding.AwayFromZero) == Math.Round(importeConIva, 2, MidpointRounding.AwayFromZero))
            {
                return "G21";
            }
            if (porcentajeIva == .10M || Math.Round(importeSinIva * 1.1M, 2, MidpointRounding.AwayFromZero) == Math.Round(importeConIva, 2, MidpointRounding.AwayFromZero))
            {
                return "R10";
            }
            if (porcentajeIva == .04M || Math.Round(importeSinIva * 1.04M, 2, MidpointRounding.AwayFromZero) == Math.Round(importeConIva, 2, MidpointRounding.AwayFromZero))
            {
                return "SR";
            }
            throw new ArgumentException(string.Format("Tipo de IVA {0} no definido", porcentajeIva.ToString("p")));
        }

        internal sealed class DecisionIva
        {
            public string TipoIva { get; set; }
            /// <summary>Texto para los comentarios del pedido si la tienda no cuadra con la ficha; null si cuadra.</summary>
            public string Aviso { get; set; }
        }

        // Porcentaje de los tipos de IVA de producto con un cliente nacional normal (ParametrosIVA de G21).
        private static readonly Dictionary<string, decimal> PORCENTAJE_IVA_PRODUCTO = new(StringComparer.OrdinalIgnoreCase)
        {
            ["G21"] = .21M, ["R10"] = .10M, ["SR"] = .04M, ["EX"] = 0
        };

        /// <summary>
        /// NestoAPI#583: el tipo de IVA de una línea de producto lo manda su ficha en Nesto (los cursos son EX y
        /// llegan de la tienda al 0 %, que antes se convertía en G21). El precio de la tienda solo sirve para
        /// avisar si no cuadra con la ficha, o para deducirlo si no hay ficha (como antes).
        /// </summary>
        internal static DecisionIva DecidirIvaLinea(string producto, string ivaFicha, decimal porcentajeIvaTienda, decimal importeSinIva)
        {
            if (string.IsNullOrWhiteSpace(ivaFicha))
            {
                decimal importeConIva = importeSinIva * (1 + porcentajeIvaTienda);
                return new DecisionIva { TipoIva = TipoIvaPorPrecio(porcentajeIvaTienda, importeSinIva, importeConIva) };
            }

            string tipoFicha = ivaFicha.Trim();
            string aviso = null;
            // Una línea a 0 € (regalo) no dice nada del IVA: no se compara.
            if (importeSinIva != 0 && PORCENTAJE_IVA_PRODUCTO.TryGetValue(tipoFicha, out decimal porcentajeFicha) && porcentajeFicha != porcentajeIvaTienda)
            {
                aviso = $"ATENCIÓN IVA: el producto {producto?.Trim()} viene de la tienda al {porcentajeIvaTienda:P0} y su ficha es {tipoFicha}; se ha puesto {tipoFicha}. Revisa el precio.";
            }
            return new DecisionIva { TipoIva = tipoFicha, Aviso = aviso };
        }

        // Cuentas contables que Prestashop envía como producto en order_rows
        private static readonly HashSet<string> CUENTAS_CONTABLES_PRESTASHOP = new() { "62400003", "62700020" };

        internal static bool EsCuentaContable(string productoRef)
        {
            return !string.IsNullOrEmpty(productoRef) && CUENTAS_CONTABLES_PRESTASHOP.Contains(productoRef);
        }

        private static readonly int[] PORCENTAJES_CONOCIDOS = { 5, 10, 15, 20, 25, 30, 100 };

        /// <summary>Los porcentajes que son vouchers de la tienda (NestoAPI#203) o el pedido entero gratis: nunca se leen como N+M.</summary>
        private static readonly decimal[] PORCENTAJES_VOUCHER_TIENDA = { 5, 15, 100 };

        internal static decimal DetectarPorcentajeConocido(decimal totalDescuentosSinIva, decimal totalProductosSinIva)
        {
            if (totalProductosSinIva == 0)
            {
                return 0;
            }

            foreach (int porcentaje in PORCENTAJES_CONOCIDOS)
            {
                decimal descuentoEsperado = Math.Round(totalProductosSinIva * porcentaje / 100, 2, MidpointRounding.AwayFromZero);
                if (descuentoEsperado == totalDescuentosSinIva)
                {
                    return porcentaje;
                }
            }

            return 0;
        }

        /// <summary>
        /// Reparte el descuento de la tienda que queda tras el cheque regalo y el cupón de Nesto. Devuelve un aviso
        /// para el pedido (o null) cuando el descuento podría ser el regalo de un N+M pero no se sabe de qué línea.
        /// </summary>
        internal static string AplicarDescuentoCupon(
            ICollection<LineaPedidoVentaDTO> lineas,
            decimal totalDescuentosSinIva,
            decimal totalProductosSinIva,
            decimal totalDescuentosConIva,
            string formaVenta,
            string iva,
            string usuario,
            ICollection<LineaPedidoVentaDTO> regalosGanavisiones = null,
            decimal importeRegalosGanavisionesSinIva = 0)
        {
            // Ganavisiones (16/12/26): las líneas de regalo ya están al 100 % y al precio de la tienda; el reparto del resto no las toca ni las cuenta
            bool EsRegaloGanavision(LineaPedidoVentaDTO l) => regalosGanavisiones != null && regalosGanavisiones.Contains(l);
            List<LineaPedidoVentaDTO> lineasDescontables = lineas.Where(l => l.tipoLinea == 1 && !EsRegaloGanavision(l)).ToList();

            // Issue #328: Calcular total descontable desde las líneas (tipoLinea == 1),
            // excluyendo cuentas contables como la comisión contrarreembolso que
            // Prestashop incluye en total_products pero no deben recibir descuento
            decimal totalDescontable = lineasDescontables
                .Sum(l => Math.Round(l.PrecioUnitario * l.Cantidad, 2, MidpointRounding.AwayFromZero));

            decimal porcentajeDetectado = DetectarPorcentajeConocido(totalDescuentosSinIva, totalDescontable);

            // Ganavisiones: si la tienda calcula el porcentaje contando también las unidades regaladas (a lo que valían en la tienda), se
            // reconoce igual; el porcentaje se aplica solo a las líneas de pago
            if (porcentajeDetectado == 0 && importeRegalosGanavisionesSinIva > 0)
            {
                porcentajeDetectado = DetectarPorcentajeConocido(totalDescuentosSinIva, totalDescontable + importeRegalosGanavisionesSinIva);
            }

            // Fallback: intentar con el total de Prestashop (por si coincide)
            if (porcentajeDetectado == 0 && totalDescontable != totalProductosSinIva)
            {
                porcentajeDetectado = DetectarPorcentajeConocido(totalDescuentosSinIva, totalProductosSinIva);
            }

            // Feria online 11/26: un 8+2 (20 %) o un 3+1 (25 %) de una sola referencia también «parece» un porcentaje
            // conocido. Si no es uno de los vouchers de la tienda (5 %, 15 %, todo gratis) y el descuento cuadra con
            // unidades enteras de regalo, se toma como N+M; si no cuadra, como porcentaje (lo de siempre).
            if (porcentajeDetectado > 0 && !PORCENTAJES_VOUCHER_TIENDA.Contains(porcentajeDetectado)
                && AplicarRegaloUnidades(lineas, totalDescuentosSinIva, totalDescuentosConIva) == ResultadoRegaloUnidades.Aplicado)
            {
                return null;
            }

            if (porcentajeDetectado > 0)
            {
                foreach (var lineaProducto in lineasDescontables)
                {
                    lineaProducto.DescuentoLinea = porcentajeDetectado / 100;
                }
            }
            else if (AplicarRegaloLineaCompleta(lineasDescontables, totalDescuentosSinIva))
            {
                // Issue #350: el cupón coincide con el importe exacto de una línea → ese producto va
                // gratis (100% en esa línea), en vez de añadir una línea TiCKET que distorsiona stats.
            }
            else
            {
                // Feria online 11/26: el N+M de la tienda descuenta el valor de las unidades de regalo. Si el
                // descuento es exactamente k unidades de una línea (k < cantidad), entran como regalo.
                ResultadoRegaloUnidades regalo = AplicarRegaloUnidades(lineas, totalDescuentosSinIva, totalDescuentosConIva);
                if (regalo == ResultadoRegaloUnidades.Aplicado)
                {
                    return null;
                }
                // Descuento fijo: mantener como línea TICKET
                lineas.Add(CrearLineaCupon(totalDescuentosConIva, "CUPÓN DE DESCUENTO", formaVenta, iva, usuario));
                if (regalo == ResultadoRegaloUnidades.Ambiguo)
                {
                    return $"REVISAR REGALO: el descuento de la tienda ({Math.Round(totalDescuentosConIva, 2, MidpointRounding.AwayFromZero):0.00} € IVA incl.) " +
                        "podría ser el regalo de una oferta N+M, pero no se sabe de qué línea. Se ha dejado como cupón (TiCKET): revise el regalo.";
                }
            }
            return null;
        }

        internal enum ResultadoRegaloUnidades
        {
            NoCuadra,
            Aplicado,
            Ambiguo
        }

        /// <summary>Tolerancia por unidad de regalo al comparar el descuento de PrestaShop (PHP) con las unidades.</summary>
        internal const decimal TOLERANCIA_REGALO_POR_UNIDAD = 0.01M;
        private const int MAXIMO_COMBINACIONES_REGALO = 100000;

        /// <summary>
        /// Feria online 11/26 (decisión de Carlos, 10/11/26): el módulo de N+M de la tienda (6+1, 10+1, 8+2, aceites 3+1…)
        /// descuenta del carrito el valor de las unidades de regalo. Si el descuento coincide con k unidades (1 ≤ k &lt; cantidad)
        /// de una línea de producto, esas k unidades se pasan a regalo con la MISMA forma que la plantilla de Nesto
        /// (PlantillaVentaState: línea de pago y línea de oferta del mismo producto a precio 0, sin descuentos, AplicarDescuento
        /// = false, las dos con el mismo número de <c>oferta</c>), que es la que acepta ValidadorOfertasPermitidas de la API.
        ///
        /// <para>Varios N+M en el mismo pedido: se busca por precio unitario cuántas unidades de regalo de cada precio suman el
        /// descuento; gana la solución con menos unidades si es la única con ese mínimo. Si no hay ninguna → NoCuadra; si hay
        /// varias igual de buenas → Ambiguo (en los dos casos no se toca nada y queda el TiCKET de siempre). Las líneas de una
        /// sola unidad no entran: un regalo de línea entera es Nesto#350.</para>
        ///
        /// <para>Se compara contra el descuento sin IVA (unidades al precio de la línea) y contra el descuento con IVA
        /// (unidades con el IVA de la línea), con <see cref="TOLERANCIA_REGALO_POR_UNIDAD"/> por unidad (redondeos de PHP).</para>
        /// </summary>
        internal static ResultadoRegaloUnidades AplicarRegaloUnidades(ICollection<LineaPedidoVentaDTO> lineas, decimal totalDescuentosSinIva, decimal totalDescuentosConIva)
        {
            if (lineas == null || totalDescuentosSinIva <= 0)
            {
                return ResultadoRegaloUnidades.NoCuadra;
            }

            List<LineaPedidoVentaDTO> candidatas = lineas
                .Where(l => l.tipoLinea == 1 && l.Cantidad >= 2 && l.PrecioUnitario > 0 && l.DescuentoLinea == 0
                    && l.oferta == null && !string.Equals(l.Producto?.Trim(), "TiCKET", StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (!candidatas.Any())
            {
                return ResultadoRegaloUnidades.NoCuadra;
            }

            // Un grupo por precio unitario (con su IVA): da igual de qué línea del grupo salga el regalo para el importe.
            var grupos = candidatas
                .GroupBy(l => (Precio: Math.Round(l.PrecioUnitario, 4), Iva: l.PorcentajeIva))
                .Select(g => new { g.Key.Precio, g.Key.Iva, Maximo = g.Max(l => l.Cantidad) - 1, Lineas = g.ToList() })
                .ToList();

            long combinaciones = 1;
            foreach (var grupo in grupos)
            {
                combinaciones *= grupo.Maximo + 1;
                if (combinaciones > MAXIMO_COMBINACIONES_REGALO)
                {
                    return ResultadoRegaloUnidades.NoCuadra;
                }
            }

            int[] actual = new int[grupos.Count];
            List<int[]> mejores = new();
            int mejorTotal = int.MaxValue;
            for (long n = 0; n < combinaciones; n++)
            {
                long resto = n;
                int total = 0;
                decimal importeSinIva = 0;
                decimal importeConIva = 0;
                for (int i = 0; i < grupos.Count; i++)
                {
                    int tamano = grupos[i].Maximo + 1;
                    actual[i] = (int)(resto % tamano);
                    resto /= tamano;
                    total += actual[i];
                    importeSinIva += actual[i] * grupos[i].Precio;
                    importeConIva += actual[i] * Math.Round(grupos[i].Precio * (1 + grupos[i].Iva), 2, MidpointRounding.AwayFromZero);
                }
                if (total == 0 || total > mejorTotal)
                {
                    continue;
                }
                decimal tolerancia = TOLERANCIA_REGALO_POR_UNIDAD * total;
                bool cuadra = Math.Abs(importeSinIva - totalDescuentosSinIva) <= tolerancia
                    || Math.Abs(importeConIva - totalDescuentosConIva) <= tolerancia;
                if (!cuadra)
                {
                    continue;
                }
                if (total < mejorTotal)
                {
                    mejorTotal = total;
                    mejores.Clear();
                }
                mejores.Add((int[])actual.Clone());
            }

            if (mejores.Count == 0)
            {
                return ResultadoRegaloUnidades.NoCuadra;
            }
            if (mejores.Count > 1)
            {
                return ResultadoRegaloUnidades.Ambiguo;
            }

            int siguienteOferta = (lineas.Where(l => l.oferta.HasValue).Select(l => l.oferta.Value).DefaultIfEmpty(0).Max()) + 1;
            for (int i = 0; i < grupos.Count; i++)
            {
                int unidades = mejores[0][i];
                if (unidades == 0)
                {
                    continue;
                }
                // Determinista: la primera línea del grupo (en el orden del pedido) que admite esas unidades dejando alguna de pago.
                LineaPedidoVentaDTO linea = grupos[i].Lineas.First(l => l.Cantidad > unidades);
                PasarUnidadesARegalo(lineas, linea, unidades, siguienteOferta++);
            }
            return ResultadoRegaloUnidades.Aplicado;
        }

        /// <summary>La forma de la plantilla (PlantillaVentaState): la línea de pago con N y la de oferta con k a precio 0.</summary>
        private static void PasarUnidadesARegalo(ICollection<LineaPedidoVentaDTO> lineas, LineaPedidoVentaDTO linea, int unidades, int oferta)
        {
            LineaPedidoVentaDTO lineaRegalo = linea.ShallowCopy();
            linea.Cantidad -= unidades;
            linea.oferta = oferta;
            lineaRegalo.id = 0;
            lineaRegalo.Cantidad = unidades;
            lineaRegalo.PrecioUnitario = 0;
            lineaRegalo.DescuentoLinea = 0;
            lineaRegalo.DescuentoProducto = 0;
            lineaRegalo.AplicarDescuento = false;
            lineaRegalo.oferta = oferta;
            if (lineas is IList<LineaPedidoVentaDTO> lista)
            {
                lista.Insert(lista.IndexOf(linea) + 1, lineaRegalo);
            }
            else
            {
                lineas.Add(lineaRegalo);
            }
        }

        /// <summary>La línea TiCKET (cantidad −1) de un descuento fijo de la tienda.</summary>
        internal static LineaPedidoVentaDTO CrearLineaCupon(decimal importeConIva, string texto, string formaVenta, string iva, string usuario)
        {
            LineaPedidoVentaDTO lineaCupon = new()
            {
                almacen = "ALG",
                AplicarDescuento = false,
                Cantidad = -1,
                delegacion = "ALG",
                formaVenta = formaVenta,
                estado = 1,
                fechaEntrega = DateTime.Today,
                iva = "G21",
                PrecioUnitario = importeConIva,
                Producto = "TiCKET",
                texto = texto,
                tipoLinea = 1, // producto
                Usuario = usuario
            };

            if (iva != null)
            {
                lineaCupon.PrecioUnitario /= 1.21M;
                lineaCupon.PorcentajeIva = .21M;
            }

            return lineaCupon;
        }

        /// <summary>
        /// Issue #350: si el importe del cupón (sin IVA) coincide exactamente con el importe de una
        /// ÚNICA línea de producto, ese producto es un regalo → 100% de descuento en esa línea.
        /// Si coinciden varias líneas el caso es ambiguo (no sabemos cuál es el regalo) y se deja
        /// como cupón/TiCKET. Devuelve true si aplicó el descuento.
        /// </summary>
        internal static bool AplicarRegaloLineaCompleta(ICollection<LineaPedidoVentaDTO> lineas, decimal totalDescuentosSinIva)
        {
            if (totalDescuentosSinIva <= 0)
            {
                return false;
            }

            var lineasQueCoinciden = lineas
                .Where(l => l.tipoLinea == 1 &&
                            Math.Round(l.PrecioUnitario * l.Cantidad, 2, MidpointRounding.AwayFromZero) == totalDescuentosSinIva)
                .ToList();

            if (lineasQueCoinciden.Count != 1)
            {
                return false;
            }

            lineasQueCoinciden[0].DescuentoLinea = 1m;
            return true;
        }

        internal class DatosEnvioConfirmarPrestashop
        {
            public string AgenciaId { get; set; }
            public string NumeroSeguimiento { get; set; }
        }
    }
}

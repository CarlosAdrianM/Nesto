using CommunityToolkit.Mvvm.ComponentModel;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Nesto.Infrastructure.Models
{
    /// <summary>
    /// Nesto#518 (NestoAPI#613): un cupón de descuento de un evento (o manual), tal y como lo contestan
    /// <c>GET api/Clientes/{empresa}/{cliente}/Cupones</c> y <c>GET api/Cupones/{codigo}</c>. Las reglas las pone la API:
    /// aquí solo se enseña y se manda la línea con el código.
    /// </summary>
    public class CuponDTO
    {
        public int Id { get; set; }
        /// <summary>«EV-2610-7K3Q» (evento) o «MN-2610-…» (manual).</summary>
        public string Codigo { get; set; }
        public string Empresa { get; set; }
        public string Cliente { get; set; }
        public string Contacto { get; set; }
        /// <summary>IVA incluido: lo que se descuenta del pedido.</summary>
        public decimal Importe { get; set; }
        /// <summary>El pedido tiene que llevar al menos esto de productos, IVA incluido (el doble del cupón).</summary>
        public decimal PedidoMinimo { get; set; }
        /// <summary>Evento o Manual.</summary>
        public string Origen { get; set; }
        public int? EventoId { get; set; }
        public string Evento { get; set; }
        /// <summary>El motivo de un cupón manual.</summary>
        public string Motivo { get; set; }
        public DateTime FechaEmision { get; set; }
        public DateTime ValidoDesde { get; set; }
        public DateTime Caducidad { get; set; }
        /// <summary>Emitido, Activo, Usado, Anulado o Caducado.</summary>
        public string Estado { get; set; }
        /// <summary>Solo true con Activo.</summary>
        public bool SePuedeUsar { get; set; }
        /// <summary>La frase para el usuario, redactada por la API («Tiene un cupón de 50,00 €…»).</summary>
        public string Mensaje { get; set; }
        /// <summary>El producto de la línea del cupón (CUPONEVENTO).</summary>
        public string Producto { get; set; }
        /// <summary>«Cupón EV-2610-7K3Q (Masterclass Cloasma)»: el texto que pondrá la API en la línea.</summary>
        public string TextoLinea { get; set; }
        public int? UsadoEnPedido { get; set; }
        public string FacturaUso { get; set; }
        public DateTime? FechaUso { get; set; }
        public string FacturaOrigen { get; set; }
        /// <summary>
        /// Nesto#547 (NestoAPI#694): dónde se usó: «PrestaShop» si lo canjeó la tienda online (entonces UsadoEnPedido es null
        /// hasta que entra el pedido en Nesto). Null en los usados en Nesto.
        /// </summary>
        public string CanalUso { get; set; }
        /// <summary>Nesto#547: la referencia del pedido de la tienda donde se usó (la que Nesto guarda como PedidoCanalId).</summary>
        public string PedidoCanal { get; set; }
        /// <summary>Nesto#547: lo que descontó la tienda, IVA incluido.</summary>
        public decimal? ImporteDescontado { get; set; }
        /// <summary>
        /// Nesto#648 (NestoAPI#885): el cupón todavía no vale (Emitido) y quien consulta puede adelantarlo, como excepción y con
        /// motivo (<c>POST api/Cupones/{codigo}/Adelantar</c>). Con una API anterior no viene: false.
        /// </summary>
        public bool SePuedeAdelantar { get; set; }
        /// <summary>
        /// Nesto#648 (NestoAPI#910): el cupón se adelantó como excepción (se usó antes de la fecha en que empezaba a valer). Con
        /// una API anterior no viene: false.
        /// </summary>
        public bool Adelantado { get; set; }
        /// <summary>Nesto#648 (NestoAPI#910): quién lo adelantó (usuario sin dominio). Null si no está adelantado.</summary>
        public string AdelantadoPor { get; set; }
        /// <summary>Nesto#648 (NestoAPI#910): cuándo se adelantó (fecha y hora). Null si no está adelantado.</summary>
        public DateTime? AdelantadoEl { get; set; }
    }

    /// <summary>Nesto#648 (NestoAPI#885): <c>POST api/Cupones/{codigo}/Adelantar</c>, motivo obligatorio (1..500).</summary>
    public class AdelantarCuponDTO
    {
        public string Motivo { get; set; }
    }

    /// <summary>Nesto#518: <c>POST api/Cupones</c>, cupón sin evento (solo Dirección, con motivo obligatorio).</summary>
    public class CrearCuponManualDTO
    {
        public string Empresa { get; set; }
        public string Cliente { get; set; }
        public string Contacto { get; set; }
        /// <summary>IVA incluido.</summary>
        public decimal Importe { get; set; }
        public string Motivo { get; set; }
        /// <summary>Opcional: si no va, hoy.</summary>
        public DateTime? ValidoDesde { get; set; }
        /// <summary>
        /// Carlos 29/10/26: el pedido mínimo (€, productos con IVA) para usar el cupón. Opcional: si no va, la API pone 200.
        /// </summary>
        public decimal? PedidoMinimo { get; set; }
    }

    /// <summary>Nesto#518: <c>POST api/Cupones/{codigo}/Anular</c> (Administración y Dirección).</summary>
    public class AnularCuponDTO
    {
        /// <summary>Opcional: si no va, la API pone «Devolución del curso.».</summary>
        public string Motivo { get; set; }
    }

    /// <summary>
    /// Nesto#518 (NestoAPI#614, pendiente en la API): un cupón que el cliente ha gastado en la tienda PrestaShop.
    /// Contrato supuesto de <c>POST api/Cupones/{codigo}/Usar</c>: con una API que no lo tenga, 404 y no pasa nada.
    /// </summary>
    public class UsoCuponTiendaDTO
    {
        public string Empresa { get; set; }
        public int Pedido { get; set; }
        /// <summary>«PrestaShop».</summary>
        public string Canal { get; set; }
        /// <summary>La referencia del pedido en la tienda.</summary>
        public string PedidoCanal { get; set; }
        /// <summary>Lo que descontó la tienda, IVA incluido.</summary>
        public decimal ImporteDescontado { get; set; }
    }

    /// <summary>Nesto#518: lo que comparten la plantilla, el detalle del pedido, la ficha del cliente y CanalesExternos.</summary>
    public static class ReglasCupon
    {
        public const string ESTADO_EMITIDO = "Emitido";
        public const string ESTADO_ACTIVO = "Activo";
        public const string ESTADO_USADO = "Usado";
        public const string ESTADO_ANULADO = "Anulado";
        public const string ESTADO_CADUCADO = "Caducado";

        public const string ORIGEN_EVENTO = "Evento";
        public const string ORIGEN_MANUAL = "Manual";

        /// <summary>El producto ficticio de la línea (NestoAPI Cupones:Producto). Manda el que diga la API en el DTO.</summary>
        public const string PRODUCTO_POR_DEFECTO = "CUPONEVENTO";

        /// <summary>El IVA con el que la plantilla saca la base aproximada (la exacta, con el recargo, la pone la API).</summary>
        public const decimal PORCENTAJE_IVA = 21M;

        private static readonly CultureInfo Espanol = CultureInfo.GetCultureInfo("es-ES");
        private static readonly Regex FormatoCodigo = new(@"^(EV|MN)-\d{4}-[0-9A-Z]{4}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>«50 €» o «12,50 €».</summary>
        public static string Euros(decimal importe)
        {
            return importe.ToString(importe == decimal.Truncate(importe) ? "N0" : "N2", Espanol) + " €";
        }

        public static string Fecha(DateTime fecha) => fecha.ToString("dd/MM/yyyy", Espanol);

        /// <summary>¿Tiene la forma de un código de cupón de Nesto (EV-2610-7K3Q, MN-2610-…)?</summary>
        public static bool EsCodigoCupon(string codigo) => !string.IsNullOrWhiteSpace(codigo) && FormatoCodigo.IsMatch(codigo.Trim());

        /// <summary>El producto de la línea del cupón: el del DTO o, si no viene, CUPONEVENTO.</summary>
        public static string ProductoDe(CuponDTO cupon)
        {
            return string.IsNullOrWhiteSpace(cupon?.Producto) ? PRODUCTO_POR_DEFECTO : cupon.Producto.Trim();
        }

        /// <summary>¿Es esta línea la de un cupón? (el producto del cupón, sin mirar mayúsculas ni el relleno de espacios)</summary>
        public static bool EsLineaDeCupon(string producto, CuponDTO cupon = null)
        {
            return !string.IsNullOrWhiteSpace(producto) && string.Equals(producto.Trim(), ProductoDe(cupon), StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// La base de la línea −1 para que el cupón descuente su importe exacto: importe / (1 + IVA + RE), a 4 decimales como
        /// LinPedidoVta.Precio (50 € al 21 % → 41,3223; con RE del 5,2 % → 39,6197). Sin IVA en el pedido, la base es el importe.
        /// Es lo que hace la API al grabar (NestoAPI#613, decisión de Carlos del 15/10/26); aquí es para que el total cuadre antes.
        /// </summary>
        /// <param name="porcentajeIva">En tanto por cien (21).</param>
        /// <param name="porcentajeRecargo">En tanto por cien (5,2).</param>
        public static decimal BaseLinea(decimal importe, bool conIva, decimal porcentajeIva = PORCENTAJE_IVA, decimal porcentajeRecargo = 0)
        {
            if (!conIva)
            {
                return importe;
            }
            return Math.Round(importe / (1 + (porcentajeIva + porcentajeRecargo) / 100M), 4, MidpointRounding.AwayFromZero);
        }

        /// <summary>«Usar el cupón de 50 €»</summary>
        public static string TextoUsar(CuponDTO cupon) => cupon == null ? null : $"Usar el cupón de {Euros(cupon.Importe)}";

        /// <summary>«Añadir el cupón de 50 €»</summary>
        public static string TextoAnadir(CuponDTO cupon) => cupon == null ? null : $"Añadir el cupón de {Euros(cupon.Importe)}";

        /// <summary>El texto de la línea (si la API no lo manda, uno parecido; la API pone el suyo al guardar).</summary>
        public static string TextoLinea(CuponDTO cupon)
        {
            if (cupon == null)
            {
                return null;
            }
            return string.IsNullOrWhiteSpace(cupon.TextoLinea) ? $"Cupón {cupon.Codigo?.Trim()}" : cupon.TextoLinea.Trim();
        }

        /// <summary>El mensaje de la API o, si no viene, uno genérico.</summary>
        public static string Mensaje(CuponDTO cupon)
        {
            if (cupon == null)
            {
                return null;
            }
            if (!string.IsNullOrWhiteSpace(cupon.Mensaje))
            {
                return cupon.Mensaje.Trim();
            }
            return cupon.SePuedeUsar
                ? $"Tiene un cupón de {Euros(cupon.Importe)} ({cupon.Codigo?.Trim()}) para un pedido de al menos {Euros(cupon.PedidoMinimo)} de productos, hasta el {Fecha(cupon.Caducidad)}."
                : $"El cliente tiene el cupón {cupon.Codigo?.Trim()}, que ahora no se puede usar.";
        }

        /// <summary>El cupón ya está aplicado en este pedido.</summary>
        public static bool EstaEnElPedido(CuponDTO cupon, int? pedido)
        {
            return cupon != null && pedido.HasValue && pedido.Value != 0 && cupon.UsadoEnPedido == pedido.Value &&
                string.Equals(cupon.Estado?.Trim(), ESTADO_USADO, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// El cupón que se ofrece al meter un pedido (uno por pedido): el que ya lleva este pedido; si no, el primero que se puede
        /// usar (la API los da en ese orden); si no, uno que valdrá más adelante (Emitido), solo para avisar. Los usados en otros
        /// pedidos, anulados y caducados no se enseñan aquí (sí en la ficha del cliente).
        /// </summary>
        public static CuponDTO ElegirParaPedido(IEnumerable<CuponDTO> cupones, int? pedidoEnEdicion)
        {
            List<CuponDTO> lista = (cupones ?? Enumerable.Empty<CuponDTO>()).Where(c => c != null && !string.IsNullOrWhiteSpace(c.Codigo)).ToList();
            return lista.FirstOrDefault(c => EstaEnElPedido(c, pedidoEnEdicion))
                ?? lista.FirstOrDefault(c => c.SePuedeUsar)
                ?? lista.FirstOrDefault(c => string.Equals(c.Estado?.Trim(), ESTADO_EMITIDO, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Lo que falta, IVA incluido, para el pedido mínimo del cupón (0 si llega). Como la API: hay que llegar (100,00 € justos
        /// valen). Lo computable lo calcula quien llama y es aproximado; al guardar manda el servidor.
        /// </summary>
        public static decimal Falta(CuponDTO cupon, decimal totalComputableConIva)
        {
            if (cupon == null || totalComputableConIva >= cupon.PedidoMinimo)
            {
                return 0;
            }
            return cupon.PedidoMinimo - totalComputableConIva;
        }

        /// <summary>«Faltan 20,00 € de productos (IVA incluido) para el pedido mínimo del cupón, 100 € (lleva 80,00 €)…» o null.</summary>
        public static string TextoFalta(CuponDTO cupon, decimal totalComputableConIva)
        {
            decimal falta = Falta(cupon, totalComputableConIva);
            if (falta <= 0)
            {
                return null;
            }
            return $"Faltan {falta.ToString("N2", Espanol)} € de productos (IVA incluido, sin cursos ni portes) para el pedido mínimo del cupón, " +
                $"{Euros(cupon.PedidoMinimo)} (lleva {totalComputableConIva.ToString("N2", Espanol)} €). Es aproximado: al guardar manda lo que diga el servidor.";
        }

        /// <summary>Para la ficha: «Usado en el pedido 930001 (factura NV2612345)», «Caduca el 30/04/2027»…</summary>
        public static string Situacion(CuponDTO cupon)
        {
            if (cupon == null)
            {
                return null;
            }
            string estado = cupon.Estado?.Trim();
            if (string.Equals(estado, ESTADO_USADO, StringComparison.OrdinalIgnoreCase))
            {
                string pedido = cupon.UsadoEnPedido.HasValue ? $"en el pedido {cupon.UsadoEnPedido}" : "en un pedido";
                string factura = string.IsNullOrWhiteSpace(cupon.FacturaUso) ? string.Empty : $" (factura {cupon.FacturaUso.Trim()})";
                string fecha = cupon.FechaUso.HasValue ? $" el {Fecha(cupon.FechaUso.Value)}" : string.Empty;
                return $"Usado {pedido}{factura}{fecha}";
            }
            if (string.Equals(estado, ESTADO_EMITIDO, StringComparison.OrdinalIgnoreCase))
            {
                return $"Vale desde el {Fecha(cupon.ValidoDesde)}";
            }
            if (string.Equals(estado, ESTADO_ACTIVO, StringComparison.OrdinalIgnoreCase))
            {
                return $"Se puede usar hasta el {Fecha(cupon.Caducidad)}";
            }
            if (string.Equals(estado, ESTADO_CADUCADO, StringComparison.OrdinalIgnoreCase))
            {
                return $"Caducó el {Fecha(cupon.Caducidad)}";
            }
            return string.IsNullOrWhiteSpace(cupon.Mensaje) ? estado : cupon.Mensaje.Trim();
        }

        /// <summary>
        /// Nesto#648: se ofrece «Usar ya (excepción)» si el cupón todavía no se puede usar y la API dice que se puede adelantar.
        /// </summary>
        public static bool SePuedeAdelantar(CuponDTO cupon)
        {
            return cupon != null && !cupon.SePuedeUsar && cupon.SePuedeAdelantar && !string.IsNullOrWhiteSpace(cupon.Codigo);
        }

        /// <summary>
        /// Nesto#648 (NestoAPI#910): «Adelantado por Manuel el 26/11/2026 a las 10:32». Sin usuario, sin «por»; sin fecha, sin
        /// «el …». Null si el cupón no está adelantado.
        /// </summary>
        public static string TextoAdelantado(CuponDTO cupon)
        {
            if (cupon == null || !cupon.Adelantado)
            {
                return null;
            }
            string texto = "Adelantado";
            if (!string.IsNullOrWhiteSpace(cupon.AdelantadoPor))
            {
                texto += $" por {cupon.AdelantadoPor.Trim()}";
            }
            if (cupon.AdelantadoEl.HasValue)
            {
                texto += $" el {Fecha(cupon.AdelantadoEl.Value)} a las {cupon.AdelantadoEl.Value.ToString("HH:mm", Espanol)}";
            }
            return texto;
        }

        /// <summary>Incidencia 1505: aviso junto a la línea del cupón recién añadida, mientras el pedido no se guarde.</summary>
        public const string AVISO_SIN_GUARDAR = "El cupón no quedará aplicado hasta que guarde el pedido.";

        public const string TITULO_SIN_GUARDAR = "Cupón sin guardar";

        /// <summary>Incidencia 1505: lo que se pregunta al ir a albarán o factura con la línea del cupón sin guardar.</summary>
        public const string PREGUNTA_SIN_GUARDAR =
            "Ha añadido el cupón pero el pedido todavía no está guardado: si sigue sin guardar, el albarán y la factura saldrán SIN el cupón.\r\n\r\n" +
            "¿Desea guardar el pedido ahora, con el cupón, antes de continuar?";

        public const string MOTIVO_PEDIDO_FACTURADO = "Este pedido ya está facturado: el cupón se puede usar en el próximo pedido.";
        public const string MOTIVO_PEDIDO_ALBARANADO = "Este pedido ya tiene albarán: el cupón se puede usar en el próximo pedido.";

        private const short ESTADO_LINEA_ALBARAN = 2;
        private const short ESTADO_LINEA_FACTURA = 4;

        /// <summary>
        /// Incidencia 1505 (Paloma, 27/11/26): por qué no se ofrece añadir el cupón a este pedido, o null si se puede. Recibe el
        /// estado de las líneas de producto del pedido (sin la del cupón). Si todas están ya en albarán o factura (estado ≥ 2) el
        /// cupón no puede ir en él: «ya está facturado» si todas están facturadas y «ya tiene albarán» si alguna está solo en
        /// albarán. Sin líneas de producto (pedido nuevo) o con alguna pendiente de albarán, null.
        /// </summary>
        public static string MotivoNoSePuedeAnadir(IEnumerable<short> estadosLineasProducto)
        {
            List<short> estados = (estadosLineasProducto ?? Enumerable.Empty<short>()).ToList();
            if (estados.Count == 0 || estados.Any(e => e < ESTADO_LINEA_ALBARAN))
            {
                return null;
            }
            return estados.All(e => e >= ESTADO_LINEA_FACTURA) ? MOTIVO_PEDIDO_FACTURADO : MOTIVO_PEDIDO_ALBARANADO;
        }

        /// <summary>Solo se anula lo que no se ha usado: Emitido o Activo.</summary>
        public static bool SePuedeAnular(CuponDTO cupon)
        {
            string estado = cupon?.Estado?.Trim();
            return string.Equals(estado, ESTADO_ACTIVO, StringComparison.OrdinalIgnoreCase)
                || string.Equals(estado, ESTADO_EMITIDO, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    /// Nesto#518: lo que enseñan la plantilla y el detalle del pedido sobre el cupón del cliente, listo para enlazar. Sin cupón
    /// (no tiene, la API es anterior a NestoAPI#613 o falla) no se ve nada.
    /// </summary>
    public class CuponVista : ObservableObject
    {
        private CuponDTO _cupon;

        public CuponDTO Cupon
        {
            get => _cupon;
            private set
            {
                if (SetProperty(ref _cupon, value))
                {
                    OnPropertyChanged(nameof(HayCupon));
                    OnPropertyChanged(nameof(SePuedeUsar));
                    OnPropertyChanged(nameof(NoSePuedeUsar));
                    OnPropertyChanged(nameof(SePuedeAdelantar));
                    OnPropertyChanged(nameof(Mensaje));
                    OnPropertyChanged(nameof(TextoAdelantado));
                    OnPropertyChanged(nameof(HayTextoAdelantado));
                    OnPropertyChanged(nameof(TextoUsar));
                    OnPropertyChanged(nameof(TextoAnadir));
                    OnPropertyChanged(nameof(Importe));
                    OnPropertyChanged(nameof(Codigo));
                }
            }
        }

        public bool HayCupon => Cupon != null;
        public bool SePuedeUsar => Cupon?.SePuedeUsar == true;
        /// <summary>Hay cupón pero todavía no vale (Emitido) o ya está en un pedido: solo se informa.</summary>
        public bool NoSePuedeUsar => Cupon != null && !Cupon.SePuedeUsar;
        /// <summary>Nesto#648: todavía no vale, pero se puede adelantar como excepción («Usar ya (excepción)»).</summary>
        public bool SePuedeAdelantar => ReglasCupon.SePuedeAdelantar(Cupon);
        public string Mensaje => ReglasCupon.Mensaje(Cupon);
        /// <summary>Nesto#648 (NestoAPI#910): «Adelantado por Manuel el 26/11/2026 a las 10:32», o null.</summary>
        public string TextoAdelantado => ReglasCupon.TextoAdelantado(Cupon);
        public bool HayTextoAdelantado => !string.IsNullOrEmpty(TextoAdelantado);
        public string TextoUsar => ReglasCupon.TextoUsar(Cupon);
        public string TextoAnadir => ReglasCupon.TextoAnadir(Cupon);
        /// <summary>IVA incluido.</summary>
        public decimal Importe => Cupon?.Importe ?? 0;
        public string Codigo => Cupon?.Codigo?.Trim();

        public void Aplicar(CuponDTO cupon)
        {
            Cupon = cupon;
        }

        public void Limpiar()
        {
            Aplicar(null);
        }
    }
}

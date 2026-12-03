using System;

namespace Nesto.Infrastructure.Models
{
    /// <summary>
    /// NestoAPI#912 (Carlos 03/12/26): el regalo de bienvenida del PRIMER pedido de un cliente, tal y como lo contesta
    /// <c>GET api/PedidosVenta/RegaloPrimerPedido</c> (200; con 204 no hay nada que proponer). Es una propuesta: la plantilla de
    /// venta y el pedido nuevo de la ventana de pedidos lo piden UNA vez por cliente y pintan la línea; el vendedor la puede quitar
    /// y entonces no vuelve sola en ese pedido. La regla (quién es «nuevo», qué producto, el stock) la pone la API.
    /// </summary>
    public class RegaloPrimerPedidoDTO
    {
        public string Producto { get; set; }
        /// <summary>El nombre del producto (el texto de la línea).</summary>
        public string Texto { get; set; }
        public int Cantidad { get; set; } = 1;
        /// <summary>El PVP de la ficha.</summary>
        public decimal Precio { get; set; }
        /// <summary>En tanto por uno: 1 = 100 %.</summary>
        public decimal Descuento { get; set; } = 1;
        public bool AplicarDescuento { get; set; } = true;
        public string Iva { get; set; }
        public string Familia { get; set; }
        public string Grupo { get; set; }
        public string Subgrupo { get; set; }
        /// <summary>«Regalo de bienvenida por su primer pedido» (de usted, listo para enseñar junto a la línea).</summary>
        public string Motivo { get; set; }
        /// <summary>El almacén por el que se ha preguntado el stock (null = todas las sedes).</summary>
        public string Almacen { get; set; }
        public int Disponible { get; set; }
        public bool HayStock { get; set; }
        /// <summary>Si no hay stock: qué pasará al guardar (de usted). Null si hay stock.</summary>
        public string AvisoStock { get; set; }
    }

    /// <summary>NestoAPI#912: las reglas de pantalla del regalo de bienvenida, comunes a la plantilla y al detalle del pedido.</summary>
    public static class ReglasRegaloPrimerPedido
    {
        public const string MOTIVO_POR_DEFECTO = "Regalo de bienvenida por su primer pedido";

        /// <summary>Lo que se pregunta y se recuerda: empresa y cliente (el contacto no cambia nada, cuenta el cliente entero).</summary>
        public static string Clave(string empresa, string cliente)
        {
            if (string.IsNullOrWhiteSpace(cliente))
            {
                return null;
            }
            string empresaLimpia = string.IsNullOrWhiteSpace(empresa) ? Shared.Constantes.Empresas.EMPRESA_DEFECTO : empresa.Trim();
            return $"{empresaLimpia}|{cliente.Trim()}";
        }

        /// <summary>Sirve para proponer: trae producto (sin él, como si no hubiera regalo).</summary>
        public static bool EsValido(RegaloPrimerPedidoDTO regalo) => !string.IsNullOrWhiteSpace(regalo?.Producto);

        /// <summary>El motivo que se enseña junto a la línea (el de la API o, si no lo trae, el de siempre).</summary>
        public static string Motivo(RegaloPrimerPedidoDTO regalo)
            => string.IsNullOrWhiteSpace(regalo?.Motivo) ? MOTIVO_POR_DEFECTO : regalo.Motivo.Trim();

        /// <summary>
        /// El tooltip del descuento del regalo: al revés que el de Outlet o campaña («no hay que quitarlo»), este sí se puede quitar.
        /// </summary>
        public static string AyudaMotivo(string motivo)
            => string.IsNullOrWhiteSpace(motivo) ? null
                : $"{motivo.Trim()}: lo propone el sistema en el primer pedido del cliente. Si no lo quiere, quite la línea (o ponga la cantidad a 0) y no se volverá a añadir en este pedido.";

        /// <summary>Las unidades que se proponen (la API manda 1; nunca menos de 1).</summary>
        public static int Cantidad(RegaloPrimerPedidoDTO regalo) => regalo == null || regalo.Cantidad < 1 ? 1 : regalo.Cantidad;

        /// <summary>El descuento de la línea en tanto por uno (la API manda 1 = 100 %; se acota a 0-1).</summary>
        public static decimal Descuento(RegaloPrimerPedidoDTO regalo)
        {
            if (regalo == null || regalo.Descuento <= 0M || regalo.Descuento > 1M)
            {
                return 1M;
            }
            return regalo.Descuento;
        }

        /// <summary>El aviso discreto de la línea: solo sin stock, con el texto de la API (o uno nuestro si no lo trae).</summary>
        public static string AvisoStock(RegaloPrimerPedidoDTO regalo)
        {
            if (regalo == null || regalo.HayStock)
            {
                return null;
            }
            return string.IsNullOrWhiteSpace(regalo.AvisoStock)
                ? $"Ahora no hay stock del producto {regalo.Producto?.Trim()}: si no lo hay al guardar, el pedido no se podrá guardar con el regalo."
                : regalo.AvisoStock.Trim();
        }

        /// <summary>
        /// La frase para el vendedor mientras el regalo esté en el pedido (en la cabecera de la plantilla y sobre las líneas del
        /// detalle): qué es y que lo puede quitar. El aviso de stock va aparte (<see cref="AvisoStock"/>), en otro color.
        /// </summary>
        public static string TextoPropuesta(RegaloPrimerPedidoDTO regalo)
        {
            if (!EsValido(regalo))
            {
                return null;
            }
            string texto = string.IsNullOrWhiteSpace(regalo.Texto) ? string.Empty : $" ({regalo.Texto.Trim()})";
            return $"{Motivo(regalo)}: se ha añadido {Cantidad(regalo)} u. del {regalo.Producto.Trim()}{texto} al 100 % de descuento. " +
                "Si no lo quiere, quítelo: no se volverá a añadir en este pedido.";
        }
    }

    /// <summary>
    /// NestoAPI#912: «se pregunta UNA vez por cliente» (el núcleo común de la plantilla y del detalle). Con otro cliente, lo de
    /// antes no vale (se quita su línea y se vuelve a preguntar); con el mismo, no se vuelve a preguntar aunque el vendedor haya
    /// quitado la línea. La versión descarta la respuesta de un cliente anterior que llegue tarde.
    /// </summary>
    public class PropuestaRegaloPrimerPedido
    {
        private string _clave;
        private int _version;

        /// <summary>El cliente (empresa|cliente) por el que ya se ha preguntado en este pedido; null si todavía por ninguno.</summary>
        public string ClavePreguntada => _clave;

        /// <summary>Lo último que se ha propuesto en este pedido (null si nada).</summary>
        public RegaloPrimerPedidoDTO Regalo { get; private set; }

        /// <summary>
        /// Si hay que preguntar por este cliente: true (y se apunta) la primera vez; false si ya se preguntó por él en este pedido
        /// o si no hay cliente. <paramref name="version"/> es la que hay que comprobar al recibir la respuesta.
        /// </summary>
        public bool EmpezarSiEsOtroCliente(string clave, out int version)
        {
            version = _version;
            if (string.IsNullOrEmpty(clave) || string.Equals(clave, _clave, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            _clave = clave;
            _version++;
            version = _version;
            Regalo = null;
            return true;
        }

        /// <summary>La respuesta que llega es todavía la del cliente y el pedido de ahora.</summary>
        public bool EsVigente(int version) => version == _version;

        /// <summary>Apunta lo que se ha propuesto (solo si la respuesta es vigente). True si hay que pintarlo.</summary>
        public bool Aplicar(int version, RegaloPrimerPedidoDTO regalo)
        {
            if (!EsVigente(version) || !ReglasRegaloPrimerPedido.EsValido(regalo))
            {
                return false;
            }
            Regalo = regalo;
            return true;
        }

        /// <summary>Pedido nuevo (otro pedido en pantalla): se olvida todo y el siguiente cliente se vuelve a preguntar.</summary>
        public void Reiniciar()
        {
            _clave = null;
            _version++;
            Regalo = null;
        }
    }
}

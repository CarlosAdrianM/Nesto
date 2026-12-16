using System.Collections.Generic;
using System.Threading.Tasks;

namespace Nesto.Modulos.CanalesExternos.Interfaces
{
    /// <summary>
    /// Nesto#340: datos de cliente que necesitan los pedidos de canales externos, servidos por
    /// GET api/Clientes/PorTelefono y GET api/Clientes/PorNif (las búsquedas ya no consultan
    /// la BD con EF).
    /// </summary>
    public class ClientePorTelefono
    {
        public string Empresa { get; set; }
        public string Cliente { get; set; }
        public string Contacto { get; set; }
        public string ContactoCobro { get; set; }
        // Nesto#340: el pedido de Prestashop se crea sobre el contacto por defecto
        public string ContactoDefecto { get; set; }
        public string Vendedor { get; set; }
        public string Iva { get; set; }
        public string ComentarioPicking { get; set; }
        public string Nombre { get; set; }
    }

    /// <summary>Lo que se lee de la ficha del producto (GET api/Productos?empresa&amp;id).</summary>
    public class FichaProductoCanal
    {
        public string Producto { get; set; }
        public string Nombre { get; set; }
        /// <summary>PVP de la ficha: la tarifa, sin IVA.</summary>
        public decimal Precio { get; set; }
        public string Iva { get; set; }
    }

    public interface IClientesPorTelefonoService
    {
        Task<List<ClientePorTelefono>> BuscarClientesPorTelefonoAsync(string telefono);
        // Nesto#340: búsqueda por NIF (exacto y, si no hay, Contains) para los pedidos de
        // Prestashop; el filtro de principales activos lo aplica el servidor
        Task<List<ClientePorTelefono>> BuscarClientesPorNifAsync(string nif);
        // Nesto#340: nº del pedido Nesto cuyos Comentarios empiezan por la referencia del canal
        // (GET api/PedidosVenta/PorReferenciaCanal); 0 = no hay. Antes lo resolvía
        // PrestashopService con EF.
        Task<int> BuscarPedidoPorReferenciaCanalAsync(string referencia);
        // NestoAPI#583: el IVA de la ficha del producto (GET api/Productos?empresa&id). Null si no existe o no
        // se puede leer: entonces la importación lo deduce del precio, como antes.
        Task<string> LeerIvaProductoAsync(string empresa, string producto);
        // Regalos de Ganavisiones de la tienda (16/12/26): la ficha del producto (la misma llamada), para poner el regalo a tarifa y con
        // su nombre, como la plantilla de venta. Null si no existe o no se puede leer.
        Task<FichaProductoCanal> LeerFichaProductoAsync(string empresa, string producto);
    }
}

using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Nesto.Modulos.PedidoCompra
{
    /// <summary>
    /// Documentos de proveedor de un pedido de compra (Carlos 10/12/26, NestoAPI «documentos de proveedor en el blob», corte 1): la factura
    /// del proveedor y lo que se adjunte. Quién ve cada uno lo decide la API por su ámbito; Nesto solo enseña lo que la API le da.
    /// </summary>
    public interface IServicioDocumentosProveedor
    {
        /// <summary>GET api/PedidosCompra/Adjuntos/PuedeGestionar. Null si la API no contesta (la sección no se enseña).</summary>
        Task<PermisosDocumentosProveedor> LeerPermisos();
        /// <summary>GET api/PedidosCompra/{empresa}/{pedido}/Adjuntos: solo los que el usuario puede ver.</summary>
        Task<List<DocumentoProveedor>> Listar(string empresa, int pedido);
        /// <summary>GET api/PedidosCompra/{empresa}/{pedido}/Adjuntos/{id}: el fichero.</summary>
        Task<byte[]> Descargar(string empresa, int pedido, int id);
        /// <summary>POST api/PedidosCompra/{empresa}/{pedido}/Adjuntos (multipart, «fichero» y «ambito»).</summary>
        Task<List<DocumentoProveedor>> Subir(string empresa, int pedido, IEnumerable<string> rutas, string ambito);
        /// <summary>DELETE api/PedidosCompra/{empresa}/{pedido}/Adjuntos/{id}?motivo= (la API no lo borra: lo quita y lo conserva).</summary>
        Task Quitar(string empresa, int pedido, int id, string motivo);
    }

    public class PermisosDocumentosProveedor
    {
        public bool PuedeVer { get; set; }
        public List<string> Ambitos { get; set; } = new List<string>();
        public string AmbitoPorDefecto { get; set; }
        public bool PuedeSubir { get; set; }
        public bool PuedeQuitar { get; set; }
    }

    /// <summary>Un documento como lo da la API (sin el contenido).</summary>
    public class DocumentoProveedor
    {
        public int Id { get; set; }
        public string Empresa { get; set; }
        public int? Pedido { get; set; }
        public string Nombre { get; set; }
        public string TipoContenido { get; set; }
        public long Tamano { get; set; }
        public string Origen { get; set; }
        public string Usuario { get; set; }
        public DateTime Fecha { get; set; }
        public string Ambito { get; set; }
        public string Proveedor { get; set; }
        public string NumeroDocumentoProv { get; set; }
        public string Tipo { get; set; }
        public bool PuedeQuitar { get; set; }
    }

    public class ServicioDocumentosProveedor : IServicioDocumentosProveedor
    {
        public const string CAMPO_AMBITO = "ambito";

        private readonly IClienteApiFactory _clienteApiFactory;
        private readonly ServicioAdjuntosApi _nucleo;

        public ServicioDocumentosProveedor(IClienteApiFactory clienteApiFactory)
        {
            _clienteApiFactory = clienteApiFactory ?? throw new ArgumentNullException(nameof(clienteApiFactory));
            _nucleo = new ServicioAdjuntosApi(_clienteApiFactory);
        }

        private static string Base(string empresa, int pedido) => $"PedidosCompra/{Uri.EscapeDataString((empresa ?? string.Empty).Trim())}/{pedido}/Adjuntos";

        public async Task<PermisosDocumentosProveedor> LeerPermisos()
        {
            try
            {
                return await _nucleo.Leer<PermisosDocumentosProveedor>("PedidosCompra/Adjuntos/PuedeGestionar", "leer los permisos de los documentos").ConfigureAwait(false);
            }
            catch (Exception)
            {
                // API vieja o caída: sin la sección
                return null;
            }
        }

        public async Task<List<DocumentoProveedor>> Listar(string empresa, int pedido) =>
            await _nucleo.Leer<List<DocumentoProveedor>>(Base(empresa, pedido), "cargar los documentos del pedido").ConfigureAwait(false) ?? new List<DocumentoProveedor>();

        public Task<byte[]> Descargar(string empresa, int pedido, int id) => _nucleo.Descargar($"{Base(empresa, pedido)}/{id}", "descargar el documento");

        public Task<List<DocumentoProveedor>> Subir(string empresa, int pedido, IEnumerable<string> rutas, string ambito) =>
            _nucleo.Subir<DocumentoProveedor>(Base(empresa, pedido), rutas, new Dictionary<string, string> { { CAMPO_AMBITO, ambito } }, "subir el documento");

        public Task Quitar(string empresa, int pedido, int id, string motivo) =>
            _nucleo.Borrar($"{Base(empresa, pedido)}/{id}?motivo={Uri.EscapeDataString((motivo ?? string.Empty).Trim())}", "quitar el documento");
    }
}

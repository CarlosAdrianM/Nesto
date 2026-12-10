using Nesto.Infrastructure.Contracts;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Nesto.Infrastructure.Shared
{
    /// <summary>
    /// Nesto#519 (NestoAPI#616): descarga, sube y borra los adjuntos de las novedades. Desde el 10/12/26, sobre el núcleo común
    /// <see cref="ServicioAdjuntosApi"/> (el mismo de los documentos de proveedor) con las direcciones de Novedades.
    /// Lanza con el mensaje de la API (la ventana se lo cuenta al usuario).
    /// </summary>
    public class ServicioAdjuntosNovedades : IServicioAdjuntosNovedades
    {
        /// <summary>Mismo tope que la API: se avisa antes de subir.</summary>
        public const long TAMANO_MAXIMO = ServicioAdjuntosApi.TAMANO_MAXIMO;

        private readonly IClienteApiFactory _clienteApiFactory;
        private readonly ServicioAdjuntosApi _nucleo;

        public ServicioAdjuntosNovedades(IClienteApiFactory clienteApiFactory)
        {
            _clienteApiFactory = clienteApiFactory ?? throw new ArgumentNullException(nameof(clienteApiFactory));
            _nucleo = new ServicioAdjuntosApi(_clienteApiFactory);
        }

        /// <summary>El Content-Type de un fichero que se puede adjuntar, o null si su extensión no se admite.</summary>
        public static string TipoDeFichero(string ruta) => ServicioAdjuntosApi.TipoDeFichero(ruta);

        public Task<byte[]> Descargar(int adjuntoId) => _nucleo.Descargar($"Novedades/Adjuntos/{adjuntoId}", "descargar el adjunto");

        public Task<List<AdjuntoNovedad>> Subir(int novedadId, IEnumerable<string> rutasFicheros) =>
            _nucleo.Subir<AdjuntoNovedad>($"Novedades/{novedadId}/Adjuntos", rutasFicheros, null, "subir el adjunto");

        public Task Borrar(int adjuntoId) => _nucleo.Borrar($"Novedades/Adjuntos/{adjuntoId}", "borrar el adjunto");
    }
}

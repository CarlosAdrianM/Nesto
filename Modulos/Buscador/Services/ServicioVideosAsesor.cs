using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.Buscador.Models;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Nesto.Modulos.Buscador.Services
{
    /// <summary>Los vídeo-protocolos para la barra de la pantalla principal (<c>GET api/Videos/Buscar</c>).</summary>
    public interface IServicioVideosAsesor
    {
        /// <summary>Como mucho <paramref name="maximo"/> vídeos. NUNCA lanza: un error o una cancelación = lista vacía.</summary>
        Task<IReadOnlyList<VideoAsesorModel>> Buscar(string texto, int maximo, CancellationToken cancelacion = default);
    }

    /// <summary>Con la misma fábrica de HttpClient que <see cref="ServicioAsesor"/> (lleva el token del empleado).</summary>
    public class ServicioVideosAsesor : IServicioVideosAsesor
    {
        private readonly IClienteApiFactory _fabrica;

        public ServicioVideosAsesor(IClienteApiFactory fabrica)
        {
            _fabrica = fabrica ?? throw new ArgumentNullException(nameof(fabrica));
        }

        /// <summary>La ruta de la petición (pura, para las pruebas).</summary>
        internal static string Ruta(string texto, int maximo)
            => $"Videos/Buscar?q={Uri.EscapeDataString(texto?.Trim() ?? string.Empty)}&skip=0&take={Math.Max(1, maximo)}";

        public async Task<IReadOnlyList<VideoAsesorModel>> Buscar(string texto, int maximo, CancellationToken cancelacion = default)
        {
            if (string.IsNullOrWhiteSpace(texto) || maximo <= 0)
            {
                return Array.Empty<VideoAsesorModel>();
            }
            try
            {
                using HttpClient client = _fabrica.Crear();
                using HttpResponseMessage respuesta = await client.GetAsync(Ruta(texto, maximo), cancelacion).ConfigureAwait(false);
                if (!respuesta.IsSuccessStatusCode)
                {
                    return Array.Empty<VideoAsesorModel>();
                }
                string cuerpo = await respuesta.Content.ReadAsStringAsync(cancelacion).ConfigureAwait(false);
                List<VideoAsesorModel> videos = JsonConvert.DeserializeObject<List<VideoAsesorModel>>(cuerpo);
                return videos?.Where(v => v != null && !string.IsNullOrWhiteSpace(v.Titulo)).Take(maximo).ToList()
                    ?? (IReadOnlyList<VideoAsesorModel>)Array.Empty<VideoAsesorModel>();
            }
            catch (Exception)
            {
                // Sin conexión, cancelada (se sigue escribiendo) o una respuesta que no se entiende: sin vídeos
                return Array.Empty<VideoAsesorModel>();
            }
        }
    }

    /// <summary>Abrir un enlace fuera de Nesto (el vídeo en el navegador). Inyectable para las pruebas.</summary>
    public interface IAbridorEnlaces
    {
        void Abrir(string url);
    }

    public class AbridorEnlacesNavegador : IAbridorEnlaces
    {
        public void Abrir(string url) => _ = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }
}

using System;

namespace Nesto.Modulos.Buscador.Models
{
    /// <summary>
    /// Buscador asesor (Carlos 18/12/26): un vídeo-protocolo de <c>GET api/Videos/Buscar</c> (el <c>VideoLookupModel</c> de la API, solo
    /// lo que pinta la barra). <see cref="TiempoAparicion"/>, <see cref="ProductoCoincidente"/> y <see cref="UrlVideoEnMomento"/> vienen
    /// cuando la coincidencia es un producto que aparece en el vídeo (NestoAPI#454).
    /// </summary>
    public class VideoAsesorModel
    {
        public int Id { get; set; }
        /// <summary>El de YouTube. La API lo manda siempre (el comentario «si no es cliente en blanco» de su modelo ya no se cumple).</summary>
        public string VideoId { get; set; }
        public string Titulo { get; set; }
        public string Descripcion { get; set; }
        public DateTime FechaPublicacion { get; set; }
        public bool EsUnProtocolo { get; set; }
        /// <summary>Solo para la tienda: el token de los empleados de Nesto lleva siempre <c>HasRecentPurchases</c>.</summary>
        public bool BloqueadoPorComprasRecientes { get; set; }
        public string UrlVideo { get; set; }
        /// <summary>Segundos desde el principio del vídeo en que aparece <see cref="ProductoCoincidente"/>.</summary>
        public int? TiempoAparicion { get; set; }
        public string ProductoCoincidente { get; set; }
        public string UrlVideoEnMomento { get; set; }
        public string UrlImagen { get; set; }
    }
}

using CommunityToolkit.Mvvm.ComponentModel;
using System;

namespace Nesto.Modules.Producto.Models
{
    public class VideoLookupModel : ObservableObject
    {
        public int Id { get; set; }
        public string VideoId { get; set; } // Si no es cliente dejamos en blanco
        public string Titulo { get; set; }
        public string Descripcion { get; set; }
        public DateTime FechaPublicacion { get; set; }
        public bool EsUnProtocolo { get; set; }
        public string UrlVideo { get; set; }
        public string UrlImagen { get; set; }

        // NestoAPI#454 (solo en Videos/Buscar): el momento del producto del vídeo que casa con lo buscado. Con él, «ver el
        // vídeo» lo abre en ese segundo (buscador asesor, Carlos 18/12/26).
        public int? TiempoAparicion { get; set; }
        public string ProductoCoincidente { get; set; }
        public string UrlVideoEnMomento { get; set; }

        /// <summary>El enlace para ver el vídeo: en el momento del producto buscado si lo hay; si no, el del vídeo.</summary>
        public string UrlParaVer => !string.IsNullOrWhiteSpace(UrlVideoEnMomento) ? UrlVideoEnMomento : UrlVideo;

        // Nesto#497: hay otro vídeo en la lista con el mismo VideoId de YouTube. No viene de la API:
        // lo marca la ventana al cargar, y puede cambiar al cargar más páginas.
        private bool _esDuplicado;
        public bool EsDuplicado
        {
            get => _esDuplicado;
            set => SetProperty(ref _esDuplicado, value);
        }
    }
}

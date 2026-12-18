using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media.Imaging;

namespace Nesto.Modulos.Buscador.Views
{
    /// <summary>true → Collapsed, false → Visible.</summary>
    public sealed class BoolInversoAVisibleConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => value is bool b && b ? Visibility.Collapsed : Visibility.Visible;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }

    /// <summary>Texto con algo → Visible; null, vacío o espacios → Collapsed. Con el parámetro «inverso», al revés.</summary>
    public sealed class TextoAVisibleConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            bool hayTexto = !string.IsNullOrWhiteSpace(value as string);
            if (string.Equals(parameter as string, "inverso", StringComparison.OrdinalIgnoreCase))
            {
                hayTexto = !hayTexto;
            }
            return hayTexto ? Visibility.Visible : Visibility.Collapsed;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }

    /// <summary>
    /// La URL de la foto → imagen que se descarga sola, reducida a lo que se pinta. Una URL mala o vacía → null (sale el hueco gris),
    /// nunca un error.
    /// </summary>
    public sealed class UrlAImagenConverter : IValueConverter
    {
        public int AltoDecodificado { get; set; } = 260;

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is not string url || string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out Uri uri))
            {
                return null;
            }
            try
            {
                var imagen = new BitmapImage();
                imagen.BeginInit();
                imagen.UriSource = uri;
                imagen.DecodePixelHeight = AltoDecodificado;
                imagen.CacheOption = BitmapCacheOption.OnLoad;
                imagen.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                imagen.EndInit();
                return imagen;
            }
            catch (Exception)
            {
                return null;
            }
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }
}

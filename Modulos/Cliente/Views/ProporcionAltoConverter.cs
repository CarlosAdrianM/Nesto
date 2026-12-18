using System;
using System.Globalization;
using System.Windows.Data;

namespace Nesto.Modulos.Cliente
{
    /// <summary>
    /// 18/12/26 (ventana de Autorizaciones): una parte de un alto, con un mínimo. «0.3» en el parámetro = el 30 % del alto, y nunca menos de
    /// <see cref="Minimo"/>; así la cabecera de la solicitud elegida usa más alto en una pantalla grande y deja sitio a las rejillas en una pequeña.
    /// </summary>
    public class ProporcionAltoConverter : IValueConverter
    {
        public double Minimo { get; set; } = 60;

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            double alto = value is double d && !double.IsNaN(d) && !double.IsInfinity(d) ? d : 0;
            double proporcion = parameter != null && double.TryParse(parameter.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double p) ? p : 1;
            return Math.Max(Minimo, alto * proporcion);
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }
}

using Nesto.Modulos.Cajas.Models;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Nesto.Modulos.Cajas.Views
{
    /// <summary>
    /// Calidad: tablero de KPI (NestoAPI#914). El gráfico de líneas de la evolución de la fila elegida (Carlos 03/12/26). Solo pinta: el
    /// cálculo (escala, marcas, puntos, tramos, bandas) es de GeometriaGraficoEvolucion. Se redibuja al cambiar la serie y el tamaño; sin
    /// serie, sin datos o con tamaño 0 no pinta nada (null-safe al desmontar la vista).
    /// </summary>
    public class GraficoEvolucionKpi : Canvas
    {
        private const double MARGEN_IZQUIERDO = 64;
        private const double MARGEN_DERECHO = 14;
        private const double MARGEN_SUPERIOR = 8;
        private const double MARGEN_INFERIOR = 20;
        private const double DIAMETRO_PUNTO = 10;
        private const double DIAMETRO_PUNTO_MEDIANA = 5;

        public static readonly DependencyProperty SerieProperty = DependencyProperty.Register(
            nameof(Serie), typeof(SerieEvolucionKpi), typeof(GraficoEvolucionKpi),
            new FrameworkPropertyMetadata(null, (d, _) => (d as GraficoEvolucionKpi)?.Redibujar()));

        public SerieEvolucionKpi? Serie
        {
            get => (SerieEvolucionKpi?)GetValue(SerieProperty);
            set => SetValue(SerieProperty, value);
        }

        public GraficoEvolucionKpi()
        {
            Background = Brushes.White;
            ClipToBounds = true;
        }

        protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
        {
            base.OnRenderSizeChanged(sizeInfo);
            Redibujar();
        }

        // Los mismos colores que las notas de la tabla (EstiloNota de TableroKpiView): el pastel de fondo para las bandas y un tono vivo de
        // la misma familia para los puntos.
        private static readonly Brush GrisLinea = Congelado("#495057");
        private static readonly Brush GrisSinNota = Congelado("#6C757D");
        private static readonly Brush GrisMediana = Congelado("#8A8F94");
        private static readonly Brush GrisRejilla = Congelado("#E0E0E0");

        private static Brush ColorPunto(string? clave) => clave switch
        {
            ReglasTableroKpi.NOTA_POOR => Congelado("#DC3545"),
            ReglasTableroKpi.NOTA_FAIR => Congelado("#E0A800"),
            ReglasTableroKpi.NOTA_GOOD => Congelado("#198754"),
            ReglasTableroKpi.NOTA_FANTASTIC => Congelado("#0D6EFD"),
            _ => GrisSinNota
        };

        private static Brush ColorBanda(string clave) => clave switch
        {
            ReglasTableroKpi.NOTA_POOR => Congelado("#F8D7DA"),
            ReglasTableroKpi.NOTA_FAIR => Congelado("#FFF3CD"),
            ReglasTableroKpi.NOTA_GOOD => Congelado("#D1E7DD"),
            ReglasTableroKpi.NOTA_FANTASTIC => Congelado("#CFE2FF"),
            _ => Brushes.Transparent
        };

        private static Brush Congelado(string color)
        {
            var pincel = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
            pincel.Freeze();
            return pincel;
        }

        private void Redibujar()
        {
            Children.Clear();
            SerieEvolucionKpi? serie = Serie;
            double ancho = ActualWidth;
            double alto = ActualHeight;
            if (serie == null || ancho <= 0 || alto <= 0)
            {
                return;
            }
            GraficoEvolucionCalculado grafico = GeometriaGraficoEvolucion.Calcular(serie);
            if (!grafico.HayDatos)
            {
                var texto = new TextBlock
                {
                    Text = grafico.Mensaje,
                    Foreground = Brushes.DimGray,
                    FontStyle = FontStyles.Italic,
                    TextWrapping = TextWrapping.Wrap,
                    Width = ancho
                };
                SetLeft(texto, 0);
                SetTop(texto, 4);
                Children.Add(texto);
                return;
            }

            double x0 = MARGEN_IZQUIERDO;
            double y0 = MARGEN_SUPERIOR;
            double w = ancho - MARGEN_IZQUIERDO - MARGEN_DERECHO;
            double h = alto - MARGEN_SUPERIOR - MARGEN_INFERIOR;
            if (w <= 10 || h <= 10)
            {
                return;
            }
            double X(double x) => x0 + x * w;
            double Y(double y) => y0 + (1 - y) * h;

            foreach (BandaGraficoKpi banda in grafico.Bandas)
            {
                var rectangulo = new Rectangle { Width = w, Height = System.Math.Max(0, Y(banda.YDesde) - Y(banda.YHasta)), Fill = ColorBanda(banda.ClaveColor), Opacity = 0.7 };
                SetLeft(rectangulo, x0);
                SetTop(rectangulo, Y(banda.YHasta));
                Children.Add(rectangulo);
            }

            foreach (MarcaEjeGrafico marca in grafico.Marcas)
            {
                double y = Y(marca.Y);
                Children.Add(new Line { X1 = x0, X2 = x0 + w, Y1 = y, Y2 = y, Stroke = GrisRejilla, StrokeThickness = 1 });
                var etiqueta = new TextBlock { Text = marca.Texto, FontSize = 10, Foreground = Brushes.DimGray, Width = MARGEN_IZQUIERDO - 6, TextAlignment = TextAlignment.Right };
                SetLeft(etiqueta, 0);
                SetTop(etiqueta, y - 7);
                Children.Add(etiqueta);
            }

            foreach (EtiquetaEjeXGrafico etiquetaX in grafico.EtiquetasX)
            {
                if (!etiquetaX.Visible)
                {
                    continue;
                }
                var etiqueta = new TextBlock { Text = etiquetaX.Texto, FontSize = 10, Foreground = Brushes.DimGray, Width = 40, TextAlignment = TextAlignment.Center };
                SetLeft(etiqueta, X(etiquetaX.X) - 20);
                SetTop(etiqueta, y0 + h + 3);
                Children.Add(etiqueta);
            }

            // La mediana del resto, debajo de la línea de la fila: gris, discontinua y con puntos pequeños
            foreach (TramoGraficoKpi tramo in grafico.TramosMediana)
            {
                Children.Add(new Line
                {
                    X1 = X(tramo.X1), Y1 = Y(tramo.Y1), X2 = X(tramo.X2), Y2 = Y(tramo.Y2),
                    Stroke = GrisMediana, StrokeThickness = 1.5, StrokeDashArray = new DoubleCollection { 4, 3 }
                });
            }
            foreach (PuntoGraficoKpi punto in grafico.PuntosMediana)
            {
                var elipse = new Ellipse { Width = DIAMETRO_PUNTO_MEDIANA, Height = DIAMETRO_PUNTO_MEDIANA, Fill = GrisMediana, ToolTip = punto.Descripcion };
                SetLeft(elipse, X(punto.X) - DIAMETRO_PUNTO_MEDIANA / 2);
                SetTop(elipse, Y(punto.Y) - DIAMETRO_PUNTO_MEDIANA / 2);
                Children.Add(elipse);
            }

            foreach (TramoGraficoKpi tramo in grafico.Tramos)
            {
                var linea = new Line
                {
                    X1 = X(tramo.X1), Y1 = Y(tramo.Y1), X2 = X(tramo.X2), Y2 = Y(tramo.Y2),
                    Stroke = tramo.Discontinuo ? GrisSinNota : GrisLinea, StrokeThickness = 2
                };
                if (tramo.Discontinuo)
                {
                    linea.StrokeDashArray = new DoubleCollection { 3, 2 };
                }
                Children.Add(linea);
            }

            foreach (PuntoGraficoKpi punto in grafico.Puntos)
            {
                var elipse = new Ellipse
                {
                    Width = DIAMETRO_PUNTO,
                    Height = DIAMETRO_PUNTO,
                    ToolTip = punto.Descripcion,
                    // Lo provisional, hueco y gris: todavía no es una nota definitiva
                    Fill = punto.EsProvisional ? Brushes.White : ColorPunto(punto.ClaveColor),
                    Stroke = punto.EsProvisional ? GrisSinNota : Brushes.White,
                    StrokeThickness = punto.EsProvisional ? 2 : 1
                };
                SetLeft(elipse, X(punto.X) - DIAMETRO_PUNTO / 2);
                SetTop(elipse, Y(punto.Y) - DIAMETRO_PUNTO / 2);
                Children.Add(elipse);
            }
        }
    }
}

using FakeItEasy;
using Nesto.Modulos.Cajas.Interfaces;
using Nesto.Modulos.Cajas.Models;
using Nesto.Modulos.Cajas.ViewModels;
using Nesto.Modulos.Cajas.Views;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CajasTests
{
    /// <summary>
    /// Calidad (NestoAPI#914): el color de cada nota (Carlos 16/12/26): Mal rojo, Regular naranja, Bien azul, Excelente verde; el gris sin
    /// nota. Un solo sitio (ColoresNotaKpi) para la tabla y el gráfico, con los mismos valores que la API y contraste AA.
    /// </summary>
    [TestClass]
    public class ColoresNotaKpiTests
    {
        [TestMethod]
        public void LaPeorRoja_LaMejorVerde_BienAzul_RegularNaranja()
        {
            Assert.AreEqual("#C62828", ColoresNotaKpi.Hex[ReglasTableroKpi.NOTA_POOR].Intenso);
            Assert.AreEqual("#BF5000", ColoresNotaKpi.Hex[ReglasTableroKpi.NOTA_FAIR].Intenso);
            Assert.AreEqual("#1565C0", ColoresNotaKpi.Hex[ReglasTableroKpi.NOTA_GOOD].Intenso);
            Assert.AreEqual("#2E7D32", ColoresNotaKpi.Hex[ReglasTableroKpi.NOTA_FANTASTIC].Intenso);
        }

        [TestMethod]
        public void Pinceles_CadaClaveSuColor_YSinNotaGrisOTransparente()
        {
            Assert.AreEqual(ColorDe("#C62828"), Solido(ColoresNotaKpi.Intenso("POOR")));
            Assert.AreEqual(ColorDe("#1565C0"), Solido(ColoresNotaKpi.Intenso("GOOD")));
            Assert.AreEqual(ColorDe(ColoresNotaKpi.GRIS_INTENSO), Solido(ColoresNotaKpi.Intenso(null)));
            Assert.AreEqual(ColorDe(ColoresNotaKpi.GRIS_INTENSO), Solido(ColoresNotaKpi.Intenso(ReglasTableroKpi.COLOR_PROVISIONAL)));
            Assert.AreEqual(ColorDe("#FFE5D0"), Solido(ColoresNotaKpi.Fondo("FAIR")));
            Assert.AreEqual(ColorDe("#D1E7DD"), Solido(ColoresNotaKpi.Fondo("FANTASTIC")));
            Assert.AreSame(Brushes.Transparent, ColoresNotaKpi.Fondo(null));
            Assert.AreEqual(ColorDe("#0F5132"), Solido(ColoresNotaKpi.ExcelenteTexto));
            Assert.IsTrue(ColoresNotaKpi.MalFondo.IsFrozen, "Congelados: se comparten entre hilos y vistas");
        }

        [TestMethod]
        public void Contraste_BlancoSobreIntenso_yTextoSobreFondo_AlMenosAA()
        {
            foreach (var (clave, c) in ColoresNotaKpi.Hex)
            {
                Assert.IsTrue(Contraste("#FFFFFF", c.Intenso) >= 4.5, $"{clave}: blanco sobre {c.Intenso}");
                Assert.IsTrue(Contraste(c.Texto, c.Fondo) >= 4.5, $"{clave}: {c.Texto} sobre {c.Fondo}");
            }
            Assert.IsTrue(Contraste("#FFFFFF", ColoresNotaKpi.GRIS_INTENSO) >= 4.5);
        }

        [TestMethod]
        public void Vista_LosEstilosDeLaNotaCarganConLosColoresDeColoresNotaKpi()
        {
            Exception? error = null;
            var hilo = new Thread(() =>
            {
                try
                {
                    var vista = new TableroKpiView(new TableroKpiViewModel(A.Fake<ITableroKpiService>()));
                    var estilo = (Style)vista.Resources["EstiloNota"];
                    var valor = (Style)vista.Resources["EstiloValorNota"];
                    Assert.AreSame(estilo, valor.BasedOn);
                    var malo = estilo.Triggers.OfType<DataTrigger>().Single(t => Equals(t.Value, "POOR"));
                    Assert.AreSame(ColoresNotaKpi.MalFondo, malo.Setters.OfType<Setter>().Single(s => s.Property == TextBlock.BackgroundProperty).Value);
                }
                catch (Exception ex)
                {
                    error = ex;
                }
            });
            hilo.SetApartmentState(ApartmentState.STA);
            hilo.Start();
            hilo.Join();
            if (error != null)
            {
                throw error;
            }
        }

        private static Color Solido(Brush pincel) => ((SolidColorBrush)pincel).Color;

        private static Color ColorDe(string hex) => (Color)ColorConverter.ConvertFromString(hex);

        internal static double Contraste(string a, string b)
        {
            double la = Luminancia(a);
            double lb = Luminancia(b);
            return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
        }

        private static double Luminancia(string hex)
        {
            string h = hex.TrimStart('#');
            double[] c = new[] { 0, 2, 4 }.Select(i => int.Parse(h.Substring(i, 2), NumberStyles.HexNumber) / 255.0)
                .Select(v => v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4)).ToArray();
            return (0.2126 * c[0]) + (0.7152 * c[1]) + (0.0722 * c[2]);
        }
    }
}

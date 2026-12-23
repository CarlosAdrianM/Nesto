using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Xml.Linq;

namespace CajasTests
{
    /// <summary>
    /// Carlos 23/12/26: al seleccionar una línea en «Apuntes por imputar» saltaba un error en cada cambio de fila. El botón «Adoptar como
    /// horas de un curso…» pasaba la FILA en reparto (FilaApunteProyecto) a un comando que espera el apunte (ApunteProyectoModel), y el
    /// comando lanza al preguntar si se puede ejecutar. La vista no se puede crear en un test, así que se lee el XAML.
    /// </summary>
    [TestClass]
    public class ProyectosViewComandosTests
    {
        private static string RutaDeLaVista([CallerFilePath] string estaRuta = null)
            => Path.Combine(Path.GetDirectoryName(estaRuta), "..", "Cajas", "Views", "ProyectosView.xaml");

        [TestMethod]
        public void ProyectosView_AdoptarApunte_RecibeElApunteYNoLaFilaEnReparto()
        {
            string xaml = RutaDeLaVista();
            var botones = XDocument.Load(xaml).Descendants()
                .Where(e => ((string)e.Attribute("Command") ?? string.Empty).Contains("AdoptarApunteCommand")).ToList();

            Assert.IsTrue(botones.Count > 0, "El botón de adoptar sigue en la vista");
            foreach (XElement boton in botones)
            {
                string parametro = (string)boton.Attribute("CommandParameter");
                Assert.AreNotEqual("{Binding ApunteEnReparto}", parametro, "ApunteEnReparto es la fila, no el apunte");
            }
            Assert.IsTrue(botones.Any(b => (string)b.Attribute("CommandParameter") == "{Binding ApunteEnReparto.Apunte}"));
        }
    }
}

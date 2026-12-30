using Nesto.Modulos.Buscador.Views;

namespace Nesto.Modulos.Buscador.Tests
{
    /// <summary>Cuándo coge el foco la barra del buscador al volver a Nesto (Carlos 30/12/26).</summary>
    [TestClass]
    public class ReglaFocoBuscadorTests
    {
        private static readonly SituacionFoco Vuelve = new SituacionFoco { PantallaVisible = true, VentanaActiva = true };

        [TestMethod]
        public void ConElBuscadorDelante_LoToma() => Assert.AreEqual(DecisionFoco.Tomar, ReglaFocoBuscador.Decidir(Vuelve));

        [TestMethod]
        public void NoSeLoQuitaANadie()
        {
            foreach (SituacionFoco s in new[]
            {
                Vuelve with { PantallaVisible = false },
                Vuelve with { VentanaActiva = false },
                Vuelve with { HayModal = true },
                Vuelve with { FocoEnLaBarra = true },
                Vuelve with { EscribiendoEnOtraCaja = true },
                Vuelve with { FocoEnOtraVentana = true },
                Vuelve with { MenuAbierto = true },
                Vuelve with { RatonPulsado = true, EscribiendoEnOtraCaja = true }
            })
            {
                Assert.AreEqual(DecisionFoco.Nada, ReglaFocoBuscador.Decidir(s), s.ToString());
            }
        }

        [TestMethod]
        public void SiVuelvePulsando_EsperaASoltar_ParaNoAnularElClic()
            => Assert.AreEqual(DecisionFoco.EsperarAlRaton, ReglaFocoBuscador.Decidir(Vuelve with { RatonPulsado = true }));
    }
}

using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json;
using static Nesto.Modulos.PedidoVenta.PedidoVentaModel;

namespace PedidoVentaTests
{
    /// <summary>
    /// Sugerencia 1551 (Paloma): la pestaña «Pedidos» de la ficha del cliente enseña «Estado» y «Salió» tal como los compone la API
    /// (GET PedidosVenta?vendedor=&amp;cliente=), con el detalle por día en el tooltip; con una API anterior, vacíos y sin tooltip.
    /// </summary>
    [TestClass]
    public class ResumenPedidoEstadoSalioTests
    {
        [TestMethod]
        public void LosTextosDeLaApi_LleganTalCual()
        {
            const string json = "{\"numero\":930001,\"textoEstado\":\"Facturado (15) · En curso (1)\",\"textoSalio\":\"27/11 y 01/12\"," +
                "\"detalleSalio\":\"27/11/26: 15 líneas · 01/12/26: 1 línea\"}";

            ResumenPedido resumen = JsonConvert.DeserializeObject<ResumenPedido>(json);

            Assert.AreEqual("Facturado (15) · En curso (1)", resumen.textoEstado);
            Assert.AreEqual("27/11 y 01/12", resumen.textoSalio);
            Assert.AreEqual("27/11/26: 15 líneas · 01/12/26: 1 línea", resumen.TooltipSalio);
        }

        [TestMethod]
        public void ConUnaApiAnterior_VaciosYSinTooltip()
        {
            ResumenPedido resumen = JsonConvert.DeserializeObject<ResumenPedido>("{\"numero\":930001}");

            Assert.IsNull(resumen.textoEstado);
            Assert.IsNull(resumen.textoSalio);
            Assert.IsNull(resumen.TooltipSalio);
        }
    }
}

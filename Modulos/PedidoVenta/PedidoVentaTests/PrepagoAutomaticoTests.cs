using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Models;
using Newtonsoft.Json;
using System.Collections.ObjectModel;
using System.Linq;

namespace PedidoVentaTests
{
    /// <summary>
    /// Medida 3 de los prepagos (NestoAPI, Carlos 01/12/26): un prepago con Origen (APP, ENLACE_TPV, PAGO_PLAZOS, CANAL_EXTERNO) es
    /// automático: es lo que hay en el banco. En el detalle del pedido sale de solo lectura y sin poder borrarlo; el origen se conserva
    /// y se reenvía tal cual en el PUT.
    /// </summary>
    [TestClass]
    public class PrepagoAutomaticoTests
    {
        [TestMethod]
        public void SinOrigen_EsPuestoAMano()
        {
            var prepago = new PrepagoDTO { ConceptoAdicional = "por TRN pedido 927105", Importe = 100M };

            Assert.IsFalse(prepago.EsAutomatico);
            Assert.AreEqual(string.Empty, prepago.TextoOrigen);
            Assert.IsNull(prepago.AyudaOrigen);
        }

        [DataTestMethod]
        [DataRow("APP", "App")]
        [DataRow("ENLACE_TPV", "Enlace de pago")]
        [DataRow("PAGO_PLAZOS", "Pago a plazos")]
        [DataRow("CANAL_EXTERNO", "Canal externo")]
        [DataRow(" canal_externo ", "Canal externo")]
        public void ConUnOrigenConocido_EsAutomaticoYLlevaLaAyuda(string origen, string texto)
        {
            var prepago = new PrepagoDTO { Origen = origen };

            Assert.IsTrue(prepago.EsAutomatico);
            Assert.AreEqual(texto, prepago.TextoOrigen);
            Assert.AreEqual("Cobro automático: es lo que hay en el banco y no se puede modificar.", prepago.AyudaOrigen);
        }

        [TestMethod]
        public void ConUnOrigenQueLaApiNoConoce_SeTrataComoAMano()
        {
            // Como OrigenesPrepago.Normalizar de la API: un valor desconocido es «a mano»
            var prepago = new PrepagoDTO { Origen = "OTRO" };

            Assert.IsFalse(prepago.EsAutomatico);
        }

        [TestMethod]
        public void ElOrigenSeLeeDeLaApiYSeReenviaTalCual_SinLoCalculado()
        {
            const string json = "{\"Importe\":49.9,\"CuentaContable\":\"57200020\",\"ConceptoAdicional\":\"Amazon.es 402-1\",\"Pedido\":931200,\"Origen\":\"CANAL_EXTERNO\"}";

            PrepagoDTO leido = JsonConvert.DeserializeObject<PrepagoDTO>(json);
            string reenviado = JsonConvert.SerializeObject(leido);

            Assert.AreEqual("CANAL_EXTERNO", leido.Origen);
            StringAssert.Contains(reenviado, "\"Origen\":\"CANAL_EXTERNO\"");
            Assert.IsFalse(reenviado.Contains("EsAutomatico") || reenviado.Contains("TextoOrigen") || reenviado.Contains("AyudaOrigen"),
                "Lo calculado no va en el PUT");
        }

        [TestMethod]
        public void AlClonarElPedidoParaElPut_ElOrigenNoSePierde()
        {
            var pedido = new PedidoVentaDTO { empresa = "1", numero = 931200 };
            pedido.Prepagos.Add(new PrepagoDTO { ConceptoAdicional = "Amazon.es 402-1", Importe = 49.9M, Origen = "CANAL_EXTERNO" });

            PedidoVentaDTO copia = FusionCambiosPedido.ClonarPedido(pedido);

            Assert.AreEqual("CANAL_EXTERNO", copia.Prepagos.Single().Origen);
        }

        [TestMethod]
        public void AlFusionarConElServidor_ElOrigenDelServidorSeConserva()
        {
            var foto = new PedidoVentaDTO { empresa = "1", numero = 931200, Prepagos = new ObservableCollection<PrepagoDTO>() };
            var mio = new PedidoVentaDTO { empresa = "1", numero = 931200, Prepagos = new ObservableCollection<PrepagoDTO>() };
            var servidor = new PedidoVentaDTO { empresa = "1", numero = 931200, Prepagos = new ObservableCollection<PrepagoDTO>() };
            foto.Prepagos.Add(new PrepagoDTO { ConceptoAdicional = "Amazon.es 402-1", Importe = 49.9M, Origen = "CANAL_EXTERNO" });
            mio.Prepagos.Add(new PrepagoDTO { ConceptoAdicional = "Amazon.es 402-1", Importe = 49.9M, Origen = "CANAL_EXTERNO" });
            servidor.Prepagos.Add(new PrepagoDTO { ConceptoAdicional = "Amazon.es 402-1", Importe = 49.9M, Origen = "CANAL_EXTERNO" });

            FusionCambiosPedido.Fusionar(foto, mio, servidor);

            Assert.AreEqual("CANAL_EXTERNO", servidor.Prepagos.Single().Origen);
        }
    }
}

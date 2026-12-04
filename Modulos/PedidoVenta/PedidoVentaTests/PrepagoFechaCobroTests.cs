using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Models;
using Nesto.Modulos.PedidoVenta;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;

namespace PedidoVentaTests
{
    /// <summary>
    /// Carlos 04/12/26: en el Detalle del pedido, pestaña Pago, se ve la fecha de cobro de cada prepago (Prepagos.FechaCobro, #860) y en los
    /// puestos a mano sin facturar (las transferencias que apunta Aida) se puede cambiar para poner la del banco y que cuadre al conciliar.
    /// Los automáticos y los facturados, solo lectura. El nuevo nace con la de hoy.
    /// </summary>
    [TestClass]
    public class PrepagoFechaCobroTests
    {
        private static readonly DateTime HOY = new DateTime(2026, 12, 4);

        [TestMethod]
        public void PuedeCambiarFechaCobro_SoloAManoYSinFacturar()
        {
            Assert.IsTrue(new PrepagoDTO { ConceptoAdicional = "por TRN pedido 931000" }.PuedeCambiarFechaCobro);
            Assert.IsTrue(new PrepagoDTO { Origen = "DESCONOCIDO" }.PuedeCambiarFechaCobro, "un origen desconocido es a mano, como en la API");
            Assert.IsFalse(new PrepagoDTO { Origen = "ENLACE_TPV" }.PuedeCambiarFechaCobro);
            Assert.IsFalse(new PrepagoDTO { Origen = PrepagoDTO.ORIGEN_CANAL_EXTERNO }.PuedeCambiarFechaCobro);
            Assert.IsFalse(new PrepagoDTO { Factura = "NV26/012345" }.PuedeCambiarFechaCobro);
        }

        [TestMethod]
        public void PrepagoNuevoAMano_NaceConLaFechaDeHoy()
        {
            var prepago = new PrepagoDTO();

            PedidoVentaWrapper.RellenarPrepagoPorDefecto(prepago, 931000, new List<PrepagoDTO> { prepago }, HOY.AddHours(17));

            Assert.AreEqual(HOY, prepago.FechaCobro);
        }

        [TestMethod]
        public void PrepagoNuevoEnElGrid_LlevaFecha()
        {
            var wrapper = new PedidoVentaWrapper(new PedidoVentaDTO { empresa = "1", numero = 931000 });
            var prepago = new PrepagoDTO();

            wrapper.Prepagos.Add(prepago);

            Assert.AreEqual(DateTime.Today, prepago.FechaCobro);
        }

        [TestMethod]
        public void LaFechaQueYaTraeOUnAutomatico_NoSeTocan()
        {
            var conFecha = new PrepagoDTO { FechaCobro = new DateTime(2026, 12, 1) };
            var automatico = new PrepagoDTO { Origen = "APP" };

            PedidoVentaWrapper.RellenarPrepagoPorDefecto(conFecha, 931000, new List<PrepagoDTO> { conFecha }, HOY);
            PedidoVentaWrapper.RellenarPrepagoPorDefecto(automatico, 931000, new List<PrepagoDTO> { automatico }, HOY);

            Assert.AreEqual(new DateTime(2026, 12, 1), conFecha.FechaCobro);
            Assert.IsNull(automatico.FechaCobro);
        }

        [TestMethod]
        public void LosQueVienenDelServidorSinFecha_NoSeLesPoneLaDeHoy()
        {
            // Regresión: un prepago antiguo sin fecha no puede salir con la de hoy en el PUT (cambiaría su contabilización).
            var dto = new PedidoVentaDTO { empresa = "1", numero = 931000 };
            dto.Prepagos.Add(new PrepagoDTO { ConceptoAdicional = "Transferencia", CuentaContable = "57200013", Importe = 100 });

            var wrapper = new PedidoVentaWrapper(dto);

            Assert.IsNull(wrapper.Prepagos.Single().FechaCobro);
        }

        [TestMethod]
        public void FechaCobro_ViajaEnElJsonYLasAyudasNo()
        {
            string json = JsonConvert.SerializeObject(new PrepagoDTO { FechaCobro = new DateTime(2026, 12, 3), ConceptoAdicional = "x" });
            PrepagoDTO leido = JsonConvert.DeserializeObject<PrepagoDTO>("{\"ConceptoAdicional\":\"x\",\"FechaCobro\":\"2026-12-03T00:00:00\"}");

            StringAssert.Contains(json, "\"FechaCobro\":\"2026-12-03T00:00:00\"");
            Assert.IsFalse(json.Contains("PuedeCambiarFechaCobro"));
            Assert.AreEqual(new DateTime(2026, 12, 3), leido.FechaCobro);
        }

        // ===== Guardar con una copia vieja (#873): la fecha que cambió el usuario se fusiona como el importe =====

        private static (PedidoVentaDTO Foto, PedidoVentaDTO Mio, PedidoVentaDTO Servidor) Tres(DateTime? foto, DateTime? mio, DateTime? servidor)
        {
            PedidoVentaDTO Pedido(DateTime? fecha)
            {
                var p = new PedidoVentaDTO { empresa = "1", numero = 931000 };
                p.Prepagos.Add(new PrepagoDTO { ConceptoAdicional = "por TRN pedido 931000", CuentaContable = "57200013", Importe = 100M, FechaCobro = fecha });
                return p;
            }
            return (Pedido(foto), Pedido(mio), Pedido(servidor));
        }

        [TestMethod]
        public void Fusion_ElUsuarioCambiaLaFechaYElOtroNo_SeLlevaLaDelUsuario()
        {
            var (foto, mio, servidor) = Tres(HOY, new DateTime(2026, 12, 2), HOY);

            ResultadoFusionPedido r = FusionCambiosPedido.Fusionar(foto, mio, servidor);

            Assert.AreEqual(0, r.Conflictos.Count);
            Assert.AreEqual(new DateTime(2026, 12, 2), servidor.Prepagos.Single().FechaCobro);
        }

        [TestMethod]
        public void Fusion_LosDosCambianLaFechaDistinta_Conflicto()
        {
            var (foto, mio, servidor) = Tres(HOY, new DateTime(2026, 12, 2), new DateTime(2026, 12, 1));

            ResultadoFusionPedido r = FusionCambiosPedido.Fusionar(foto, mio, servidor);

            ConflictoPedido conflicto = r.Conflictos.Single();
            StringAssert.Contains(conflicto.Etiqueta, "fecha de cobro");
            Assert.AreEqual("02/12/2026", conflicto.ValorUsted);
            Assert.AreEqual("01/12/2026", conflicto.ValorOtro);
            r.Resolver(conflicto, quedarseConLoDeUsted: true);
            Assert.AreEqual(new DateTime(2026, 12, 2), servidor.Prepagos.Single().FechaCobro);
        }

        [TestMethod]
        public void Fusion_ElUsuarioNoTocaLaFecha_SeQuedaLaDelOtro()
        {
            var (foto, mio, servidor) = Tres(HOY, HOY, new DateTime(2026, 12, 1));

            ResultadoFusionPedido r = FusionCambiosPedido.Fusionar(foto, mio, servidor);

            Assert.AreEqual(0, r.Conflictos.Count);
            Assert.AreEqual(new DateTime(2026, 12, 1), servidor.Prepagos.Single().FechaCobro);
        }

        [TestMethod]
        public void Fusion_PrepagoNuevoDelUsuario_ConservaSuFecha()
        {
            var foto = new PedidoVentaDTO { empresa = "1", numero = 931000 };
            var servidor = new PedidoVentaDTO { empresa = "1", numero = 931000 };
            var mio = new PedidoVentaDTO { empresa = "1", numero = 931000 };
            mio.Prepagos.Add(new PrepagoDTO { ConceptoAdicional = "por TRN pedido 931000", Importe = 50M, FechaCobro = new DateTime(2026, 12, 2) });

            _ = FusionCambiosPedido.Fusionar(foto, mio, servidor);

            Assert.AreEqual(new DateTime(2026, 12, 2), servidor.Prepagos.Single().FechaCobro);
        }
    }
}

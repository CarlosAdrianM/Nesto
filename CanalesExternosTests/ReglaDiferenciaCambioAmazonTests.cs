using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Modulos.CanalesExternos;
using Nesto.Modulos.CanalesExternos.Models;
using Nesto.Modulos.CanalesExternos.ViewModels;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace CanalesExternosTests
{
    /// <summary>
    /// Carlos 03/12/26: la diferencia entre el prepago (en euros al cambio del día del pedido) y lo que liquida Amazon (en euros a su
    /// cambio) va a diferencias de cambio para que la cuenta de pago del pedido quede a cero. Solo pedidos en otra divisa, pedido
    /// completo y con un tope.
    /// </summary>
    [TestClass]
    public class ReglaDiferenciaCambioAmazonTests
    {
        private const string UK = "44000049";
        private const string PEDIDO = "202-7415887-8798760";

        private static DetallePagoCanalExterno Detalle(string orderId, decimal importe, decimal promociones = 0, string cuenta = UK)
        {
            return new DetallePagoCanalExterno { ExternalId = orderId, CuentaContablePago = cuenta, Importe = importe, Promociones = promociones };
        }

        private static Dictionary<string, decimal> Prepagos(params (string pedido, decimal importe)[] prepagos)
        {
            return prepagos.ToDictionary(p => p.pedido, p => p.importe);
        }

        // ---------- La regla ----------

        [TestMethod]
        public void Perdemos_DiferenciaPositiva()
        {
            // 31,57 GBP: prepago a 1,15 = 36,31 €; Amazon liquida a 1,14 = 35,99 €
            var r = ReglaDiferenciaCambioAmazon.Calcular("GBP", new[] { Detalle(PEDIDO, 35.99M) }, Prepagos((PEDIDO, 36.31M)));

            var ajuste = r.Ajustes.Single();
            Assert.AreEqual(PEDIDO, ajuste.AmazonOrderId);
            Assert.AreEqual(UK, ajuste.CuentaPago);
            Assert.AreEqual(0.32M, ajuste.Diferencia);
            Assert.AreEqual(0, r.Avisos.Count);
        }

        [TestMethod]
        public void Ganamos_DiferenciaNegativa()
        {
            var r = ReglaDiferenciaCambioAmazon.Calcular("GBP", new[] { Detalle(PEDIDO, 36.60M) }, Prepagos((PEDIDO, 36.31M)));

            Assert.AreEqual(-0.29M, r.Ajustes.Single().Diferencia);
        }

        [TestMethod]
        public void LiquidadoEsImporteMasPromociones()
        {
            // Como el caso de NestoAPI#390: prepago − liq. + promo = 0 → con cambio, la diferencia sale sobre el neto
            var r = ReglaDiferenciaCambioAmazon.Calcular("GBP", new[] { Detalle(PEDIDO, 9.29M, -0.40M) }, Prepagos((PEDIDO, 8.95M)));

            Assert.AreEqual(8.89M, r.Ajustes.Single().Liquidado);
            Assert.AreEqual(0.06M, r.Ajustes.Single().Diferencia);
        }

        [TestMethod]
        public void VariosEnvios_DelMismoPedido_SeSuman()
        {
            var r = ReglaDiferenciaCambioAmazon.Calcular("GBP",
                new[] { Detalle(PEDIDO, 20.00M), Detalle(PEDIDO, 16.00M) }, Prepagos((PEDIDO, 36.31M)));

            Assert.AreEqual(36.00M, r.Ajustes.Single().Liquidado);
            Assert.AreEqual(0.31M, r.Ajustes.Single().Diferencia);
        }

        [TestMethod]
        public void PagoEnEuros_NuncaSeAjusta()
        {
            var r = ReglaDiferenciaCambioAmazon.Calcular("EUR", new[] { Detalle(PEDIDO, 35.99M) }, Prepagos((PEDIDO, 36.31M)));

            Assert.AreEqual(0, r.Ajustes.Count);
            Assert.AreEqual(0, r.Avisos.Count);
        }

        [TestMethod]
        public void SinDiferencia_NoHayAjuste()
        {
            var r = ReglaDiferenciaCambioAmazon.Calcular("GBP", new[] { Detalle(PEDIDO, 36.31M) }, Prepagos((PEDIDO, 36.31M)));

            Assert.AreEqual(0, r.Ajustes.Count);
        }

        [TestMethod]
        public void PasaDelTope_NoEsCambio_NoSeAjustaYSeAvisa()
        {
            // Liquidación parcial: la mitad del pedido
            var r = ReglaDiferenciaCambioAmazon.Calcular("GBP", new[] { Detalle(PEDIDO, 18.00M) }, Prepagos((PEDIDO, 36.31M)));

            Assert.AreEqual(0, r.Ajustes.Count);
            StringAssert.Contains(r.Avisos.Single(), PEDIDO);
        }

        [TestMethod]
        public void JustoEnElTope_SeAjusta()
        {
            // 3 % de 100,00 = 3,00
            var r = ReglaDiferenciaCambioAmazon.Calcular("GBP", new[] { Detalle(PEDIDO, 97.00M) }, Prepagos((PEDIDO, 100.00M)));
            Assert.AreEqual(3.00M, r.Ajustes.Single().Diferencia);

            var r2 = ReglaDiferenciaCambioAmazon.Calcular("GBP", new[] { Detalle(PEDIDO, 96.99M) }, Prepagos((PEDIDO, 100.00M)));
            Assert.AreEqual(0, r2.Ajustes.Count);
        }

        [TestMethod]
        public void ConDevolucionEnElPago_NoSeAjustaYSeAvisa()
        {
            var r = ReglaDiferenciaCambioAmazon.Calcular("GBP",
                new[] { Detalle(PEDIDO, 36.00M), Detalle(PEDIDO, -10.00M) }, Prepagos((PEDIDO, 36.31M)));

            Assert.AreEqual(0, r.Ajustes.Count);
            Assert.AreEqual(1, r.Avisos.Count);
        }

        [TestMethod]
        public void SoloDevolucion_NoSeAjustaNiSeAvisa()
        {
            var r = ReglaDiferenciaCambioAmazon.Calcular("GBP", new[] { Detalle(PEDIDO, -10.00M) }, Prepagos((PEDIDO, 36.31M)));

            Assert.AreEqual(0, r.Ajustes.Count);
            Assert.AreEqual(0, r.Avisos.Count);
        }

        [TestMethod]
        public void SinPrepagoDelPedido_NoSeAjustaYSeAvisa()
        {
            var r = ReglaDiferenciaCambioAmazon.Calcular("GBP", new[] { Detalle(PEDIDO, 35.99M) }, Prepagos());

            Assert.AreEqual(0, r.Ajustes.Count);
            StringAssert.Contains(r.Avisos.Single(), PEDIDO);
        }

        [TestMethod]
        public void SinPoderLeerLosPrepagos_NadaYUnAviso()
        {
            var r = ReglaDiferenciaCambioAmazon.Calcular("GBP", new[] { Detalle(PEDIDO, 35.99M) }, null);

            Assert.AreEqual(0, r.Ajustes.Count);
            Assert.AreEqual(1, r.Avisos.Count);
        }

        [TestMethod]
        public void OrderId_ConPrefijoFba_SeNormaliza()
        {
            Assert.AreEqual(PEDIDO, ReglaDiferenciaCambioAmazon.OrderId("FBA " + PEDIDO));
            Assert.AreEqual(PEDIDO, ReglaDiferenciaCambioAmazon.OrderId("Amazon.co.uk " + PEDIDO));
            Assert.IsNull(ReglaDiferenciaCambioAmazon.OrderId("ORDER-001"));
        }

        [TestMethod]
        public void Cuentas_LasConfirmadasPorCarlos()
        {
            Assert.AreEqual("66800001", ReglaDiferenciaCambioAmazon.CUENTA_DIFERENCIA_NEGATIVA_CAMBIO);
            Assert.AreEqual("76800000", ReglaDiferenciaCambioAmazon.CUENTA_DIFERENCIA_POSITIVA_CAMBIO);
        }

        // ---------- Los apuntes ----------

        private static PagoCanalExterno PagoGbp(params DetallePagoCanalExterno[] detalles)
        {
            return new PagoCanalExterno
            {
                PagoExternalId = "TEST_GBP_12345678901",
                MonedaOriginal = "GBP",
                Importe = detalles.Sum(d => d.Importe),
                ImporteRecibidoBanco = detalles.Sum(d => d.Importe),
                FechaPago = new System.DateTime(2026, 12, 3),
                DetallesPago = new ObservableCollection<DetallePagoCanalExterno>(detalles)
            };
        }

        [TestMethod]
        public void Apuntes_Perdida_HaberCuentaDePagoYDebe668_YLaCuentaDelPedidoSaldaACero()
        {
            var pago = PagoGbp(Detalle(PEDIDO, 35.99M));
            var cambio = ReglaDiferenciaCambioAmazon.Calcular("GBP", pago.DetallesPago, Prepagos((PEDIDO, 36.31M)));

            var apuntes = CanalesExternosPagosViewModel.GenerarApuntesContables(pago, cambio.Ajustes);

            var dif = apuntes.Where(a => a.Concepto == "Dif. cambio Pedido " + PEDIDO).ToList();
            Assert.AreEqual(2, dif.Count);
            Assert.AreEqual(0.32M, dif.Single(a => a.Cuenta == UK).Haber);
            Assert.AreEqual(0.32M, dif.Single(a => a.Cuenta == "66800001").Debe);
            Assert.IsTrue(dif.All(a => a.Asiento == 2));
            // Cuenta de pago de ese pedido: prepago 36,31 (debe, ya apuntado) − liquidación − diferencia = 0
            decimal saldo = 36.31M + apuntes.Where(a => a.Cuenta == UK && a.Concepto.Contains(PEDIDO)).Sum(a => a.Debe - a.Haber);
            Assert.AreEqual(0M, saldo);
        }

        [TestMethod]
        public void Apuntes_Ganancia_DebeCuentaDePagoYHaber768()
        {
            var pago = PagoGbp(Detalle(PEDIDO, 36.60M));
            var cambio = ReglaDiferenciaCambioAmazon.Calcular("GBP", pago.DetallesPago, Prepagos((PEDIDO, 36.31M)));

            var apuntes = CanalesExternosPagosViewModel.GenerarApuntesContables(pago, cambio.Ajustes);

            var dif = apuntes.Where(a => a.Concepto == "Dif. cambio Pedido " + PEDIDO).ToList();
            Assert.AreEqual(0.29M, dif.Single(a => a.Cuenta == UK).Debe);
            Assert.AreEqual(0.29M, dif.Single(a => a.Cuenta == "76800000").Haber);
        }

        [TestMethod]
        public void Apuntes_ElAsientoDeLaLiquidacionSigueCuadrado()
        {
            var pago = PagoGbp(Detalle(PEDIDO, 35.99M), Detalle("203-5194316-4233959", 19.80M));
            var cambio = ReglaDiferenciaCambioAmazon.Calcular("GBP", pago.DetallesPago,
                Prepagos((PEDIDO, 36.31M), ("203-5194316-4233959", 19.76M)));

            var antes = CanalesExternosPagosViewModel.GenerarApuntesContables(pago).Where(a => a.Asiento == 2).ToList();
            var despues = CanalesExternosPagosViewModel.GenerarApuntesContables(pago, cambio.Ajustes).Where(a => a.Asiento == 2).ToList();

            Assert.AreEqual(antes.Sum(a => a.Debe - a.Haber), despues.Sum(a => a.Debe - a.Haber), "Los ajustes van por parejas cuadradas");
            Assert.AreEqual(antes.Count + 4, despues.Count);
        }

        [TestMethod]
        public void Apuntes_SinAjustes_IgualQueAntes()
        {
            var pago = PagoGbp(Detalle(PEDIDO, 35.99M));

            Assert.AreEqual(CanalesExternosPagosViewModel.GenerarApuntesContables(pago).Count,
                CanalesExternosPagosViewModel.GenerarApuntesContables(pago, null).Count);
            Assert.IsFalse(CanalesExternosPagosViewModel.GenerarApuntesContables(pago).Any(a => a.Concepto.StartsWith("Dif. cambio Pedido")));
        }
    }
}

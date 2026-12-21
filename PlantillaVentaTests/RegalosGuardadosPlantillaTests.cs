using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Modulos.PlantillaVenta;
using System.Collections.Generic;
using System.Linq;

namespace PlantillaVentaTests
{
    /// <summary>
    /// Novedades 1744 y 1746 (Sancho, pedido 933707, 21/12/26): un regalo que el pedido ya lleva guardado sigue en el pedido al
    /// modificarlo con la plantilla, venga o no en la lista de regalos de hoy.
    /// </summary>
    [TestClass]
    public class RegalosGuardadosPlantillaTests
    {
        private static LineaRegalo DeLaLista(string producto, bool bloqueado = false) =>
            new LineaRegalo { producto = producto, texto = "NOMBRE " + producto, precio = 9.95M, ganavisiones = 1, iva = "G21", bloqueado = bloqueado };

        private static LineaRegalo DelPedido(string producto, int idLinea, int cantidad = 1)
        {
            var regalo = new LineaRegalo { producto = producto, texto = "BARRA DE LABIOS (BONIFICADO)", precio = 9.95M, iva = "G21" };
            regalo.cantidad = cantidad;
            regalo.idLineaPedido = idLinea;
            return regalo;
        }

        [TestMethod]
        public void Aplicar_CasoDel933707_ElRegaloGuardadoQueNoVieneEnLaListaSeConserva()
        {
            var lista = new List<LineaRegalo> { DeLaLista("43223"), DeLaLista("43227") };
            var delPedido = new List<LineaRegalo> { DelPedido("43222", 331568500), DelPedido("43223", 331568600), DelPedido("43227", 331568700) };

            List<LineaRegalo> anadidos = RegalosGuardadosPlantilla.Aplicar(lista, delPedido);

            Assert.AreEqual(1, anadidos.Count);
            Assert.AreEqual(3, lista.Count);
            LineaRegalo conservado = lista.Single(r => r.producto == "43222");
            Assert.AreEqual(1, conservado.cantidad);
            Assert.AreEqual(331568500, conservado.idLineaPedido);
            Assert.AreEqual(9.95M, conservado.precio);
            Assert.AreEqual("G21", conservado.iva);
            Assert.AreEqual("BARRA DE LABIOS", conservado.texto, "Al guardar se vuelve a poner «(BONIFICADO)»");
            Assert.AreEqual(331568600, lista.Single(r => r.producto == "43223").idLineaPedido);
            Assert.AreEqual(1, lista.Single(r => r.producto == "43227").cantidad);
        }

        [TestMethod]
        public void Aplicar_RegaloGuardadoQueHoySaleBloqueado_SeQuedaConSuCantidad()
        {
            var lista = new List<LineaRegalo> { DeLaLista("43222", bloqueado: true) };

            RegalosGuardadosPlantilla.Aplicar(lista, new[] { DelPedido("43222", 331568500, cantidad: 2) });

            Assert.IsFalse(lista[0].bloqueado);
            Assert.AreEqual(2, lista[0].cantidad);
            Assert.AreEqual(331568500, lista[0].idLineaPedido);
        }

        [TestMethod]
        public void Aplicar_RegaloDeUnBorradorSinGuardarQueNoVieneEnLaLista_NoSeAnade()
        {
            var lista = new List<LineaRegalo> { DeLaLista("43223") };

            List<LineaRegalo> anadidos = RegalosGuardadosPlantilla.Aplicar(lista, new[] { DelPedido("43222", 0) });

            Assert.AreEqual(0, anadidos.Count, "Los regalos nuevos solo se eligen de la lista, como siempre");
            Assert.AreEqual(1, lista.Count);
        }

        [TestMethod]
        public void Aplicar_RegaloDeUnBorradorSinGuardarBloqueado_SigueBloqueado()
        {
            var lista = new List<LineaRegalo> { DeLaLista("43222", bloqueado: true) };

            RegalosGuardadosPlantilla.Aplicar(lista, new[] { DelPedido("43222", 0) });

            Assert.IsTrue(lista[0].bloqueado);
            Assert.AreEqual(0, lista[0].cantidad);
        }

        [TestMethod]
        public void Aplicar_ListaVaciaSinGanavisiones_LosGuardadosSeQuedan()
        {
            var lista = new List<LineaRegalo>();

            RegalosGuardadosPlantilla.Aplicar(lista, new[] { DelPedido("43222", 331568500) });

            Assert.AreEqual(1, lista.Count);
        }

        [TestMethod]
        public void TextoSinSufijo_QuitaSoloElSufijo()
        {
            Assert.AreEqual("BARRA DE LABIOS", RegalosGuardadosPlantilla.TextoSinSufijo("BARRA DE LABIOS (BONIFICADO)  "));
            Assert.AreEqual("BARRA DE LABIOS (BONIF", RegalosGuardadosPlantilla.TextoSinSufijo("BARRA DE LABIOS (BONIF"));
            Assert.IsNull(RegalosGuardadosPlantilla.TextoSinSufijo(null));
        }
    }
}

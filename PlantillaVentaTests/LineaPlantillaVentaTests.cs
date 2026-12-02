using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Modulos.PlantillaVenta;
using System.Collections.Generic;
using System.Windows.Media;

namespace PlantillaVentaTests
{
    /// <summary>
    /// Tests para LineaPlantillaVenta
    /// Issue #286: Verificar que stockActualizado notifica cambios correctamente
    /// </summary>
    [TestClass]
    public class LineaPlantillaVentaTests
    {
        #region Nesto#462: la plantilla no admite un descuento fuera de 0-100 %

        [TestMethod]
        public void DescuentoAdmitido_QuinientosPorCiento_SeQuedaConElAnterior()
        {
            // 02/09/26: DescuentoLinea = 5.0 en el 44337 (quiso poner 50) y el pedido reventó en SQL
            Assert.AreEqual(0.10m, LineaPlantillaVenta.DescuentoAdmitido(tecleado: 5.0m, actual: 0.10m));
        }

        [TestMethod]
        public void DescuentoAdmitido_Negativo_SeQuedaConElAnterior()
        {
            Assert.AreEqual(0m, LineaPlantillaVenta.DescuentoAdmitido(-0.5m, 0m));
        }

        [TestMethod]
        public void DescuentoAdmitido_EntreCeroYCien_SeAdmite()
        {
            Assert.AreEqual(0.5m, LineaPlantillaVenta.DescuentoAdmitido(0.5m, 0.1m));
            Assert.AreEqual(1m, LineaPlantillaVenta.DescuentoAdmitido(1m, 0.1m), "el 100 % (muestras) vale");
            Assert.AreEqual(0m, LineaPlantillaVenta.DescuentoAdmitido(0m, 0.1m), "quitar el descuento vale");
        }

        [TestMethod]
        public void Descuento_AlTeclearUnoFueraDeRango_LaLineaConservaElAnterior()
        {
            LineaPlantillaVenta linea = new LineaPlantillaVenta { descuento = 0.10m };

            linea.descuento = 5.0m;

            Assert.AreEqual(0.10m, linea.descuento);
        }

        #endregion

        #region DescuentoTrasRecalcular (02/09/26: rebajas caducadas en un borrador)

        [TestMethod]
        public void DescuentoTrasRecalcular_ElQueEraElCalculado_SigueAlCalculado()
        {
            // El borrador se guardó con el 30 % de las rebajas (descuento = descuentoProducto).
            // Al borrar las rebajas el servidor calcula 0: la línea debe bajar a 0, no quedarse
            // con un 30 % "manual" que el servidor rechaza.
            decimal resultado = LineaPlantillaVenta.DescuentoTrasRecalcular(
                descuentoActual: 0.30m, descuentoProductoAnterior: 0.30m, descuentoProductoNuevo: 0m, aplicarDescuento: true);

            Assert.AreEqual(0m, resultado);
        }

        [TestMethod]
        public void DescuentoTrasRecalcular_ElQueEraElCalculado_SubeSiElNuevoEsMayor()
        {
            decimal resultado = LineaPlantillaVenta.DescuentoTrasRecalcular(0.10m, 0.10m, 0.25m, true);

            Assert.AreEqual(0.25m, resultado);
        }

        [TestMethod]
        public void DescuentoTrasRecalcular_ManualPorEncimaDelCalculado_SeConserva()
        {
            // El vendedor tecleó un 20 % con el calculado a 0: sigue siendo su decisión
            decimal resultado = LineaPlantillaVenta.DescuentoTrasRecalcular(0.20m, 0m, 0m, true);

            Assert.AreEqual(0.20m, resultado);
        }

        [TestMethod]
        public void DescuentoTrasRecalcular_ManualPorDebajoDelCalculado_SubeAlCalculado()
        {
            // Comportamiento de siempre: nunca se ofrece menos de lo que calcula el servidor
            decimal resultado = LineaPlantillaVenta.DescuentoTrasRecalcular(0.05m, 0m, 0.15m, true);

            Assert.AreEqual(0.15m, resultado);
        }

        [TestMethod]
        public void DescuentoTrasRecalcular_SinAplicarDescuento_Cero()
        {
            decimal resultado = LineaPlantillaVenta.DescuentoTrasRecalcular(0.30m, 0.30m, 0.30m, false);

            Assert.AreEqual(0m, resultado);
        }

        [TestMethod]
        public void DescuentoEsElCalculado_SoloSiCoincideYNoEsCero()
        {
            Assert.IsTrue(new LineaPlantillaVenta { descuento = 0.30m, descuentoProducto = 0.30m }.descuentoEsElCalculado);
            Assert.IsFalse(new LineaPlantillaVenta { descuento = 0.30m, descuentoProducto = 0m }.descuentoEsElCalculado, "manual");
            Assert.IsFalse(new LineaPlantillaVenta { descuento = 0m, descuentoProducto = 0m }.descuentoEsElCalculado, "sin descuento: nada que recalcular");
        }

        #endregion

        #region colorStock Tests

        [TestMethod]
        public void ColorStock_StockNoActualizado_DevuelveGris()
        {
            // Arrange
            var linea = new LineaPlantillaVenta
            {
                stockActualizado = false,
                cantidad = 1,
                cantidadDisponible = 100
            };

            // Act
            var color = linea.colorStock;

            // Assert
            Assert.AreEqual(Brushes.Gray, color);
        }

        [TestMethod]
        public void ColorStock_SuficienteStockEnAlmacen_DevuelveVerde()
        {
            // Arrange
            var linea = new LineaPlantillaVenta
            {
                stockActualizado = true,
                cantidad = 5,
                cantidadOferta = 0,
                cantidadDisponible = 10,
                StockDisponibleTodosLosAlmacenes = 20
            };

            // Act
            var color = linea.colorStock;

            // Assert
            Assert.AreEqual(Brushes.Green, color);
        }

        [TestMethod]
        public void ColorStock_SuficienteStockEnOtrosAlmacenes_DevuelveDeepPink()
        {
            // Arrange
            var linea = new LineaPlantillaVenta
            {
                stockActualizado = true,
                cantidad = 5,
                cantidadOferta = 0,
                cantidadDisponible = 2, // No suficiente en este almacen
                StockDisponibleTodosLosAlmacenes = 10 // Pero si en total
            };

            // Act
            var color = linea.colorStock;

            // Assert
            Assert.AreEqual(Brushes.DeepPink, color);
        }

        [TestMethod]
        public void ColorStock_NoHayStockEnNingunAlmacen_DevuelveRojo()
        {
            // Arrange
            var linea = new LineaPlantillaVenta
            {
                stockActualizado = true,
                cantidad = 10,
                cantidadOferta = 0,
                cantidadDisponible = 2,
                StockDisponibleTodosLosAlmacenes = 5 // No suficiente ni en total
            };

            // Act
            var color = linea.colorStock;

            // Assert
            Assert.AreEqual(Brushes.Red, color);
        }

        [TestMethod]
        public void ColorStock_NoSuficienteEnTodosAlmacenes_PeroSuficienteConPendiente_DevuelveAzul()
        {
            // Carlos (02/12/26): se recupera el azul. Antes el rojo se comprobaba primero y nunca salía.
            var linea = new LineaPlantillaVenta
            {
                stockActualizado = true,
                cantidad = 10,
                cantidadOferta = 0,
                cantidadDisponible = 5,
                cantidadPendienteRecibir = 10, // Disponible + Pendiente = 15 >= 10
                StockDisponibleTodosLosAlmacenes = 5
            };

            Assert.AreEqual(Brushes.Blue, linea.colorStock);
            StringAssert.StartsWith(linea.textoColorStock, "Azul:");
        }

        [TestMethod]
        public void ColorStock_StockFisicoSuficientePeroComprometido_DevuelveNaranja()
        {
            // Carlos (02/12/26): se recupera el naranja. Antes el rojo se comprobaba primero y nunca salía.
            var linea = new LineaPlantillaVenta
            {
                stockActualizado = true,
                cantidad = 10,
                cantidadOferta = 0,
                cantidadDisponible = 2,
                cantidadPendienteRecibir = 0,
                stock = 15, // Stock fisico suficiente pero comprometido en otros pedidos
                StockDisponibleTodosLosAlmacenes = 5
            };

            Assert.AreEqual(Brushes.DarkOrange, linea.colorStock);
            StringAssert.StartsWith(linea.textoColorStock, "Naranja:");
        }

        [TestMethod]
        public void ColorStock_StockFisicoDeOtrosAlmacenes_CuentaParaElNaranja()
        {
            var linea = new LineaPlantillaVenta
            {
                stockActualizado = true,
                cantidad = 10,
                cantidadDisponible = 0,
                stock = 3, // en mi almacén no llega...
                stocks = new List<StockAlmacenDTO>
                {
                    new StockAlmacenDTO { almacen = "ALG", stock = 3, cantidadDisponible = 0 },
                    new StockAlmacenDTO { almacen = "REI", stock = 8, cantidadDisponible = 1 } // ...pero entre todos sí (11)
                },
                StockDisponibleTodosLosAlmacenes = 1
            };

            Assert.AreEqual(Brushes.DarkOrange, linea.colorStock);
        }

        [TestMethod]
        public void ColorStock_PendienteYComprometidoALaVez_GanaElAzul_YElTooltipLoDice()
        {
            var linea = new LineaPlantillaVenta
            {
                stockActualizado = true,
                cantidad = 10,
                cantidadDisponible = 2,
                cantidadPendienteRecibir = 20,
                stock = 15,
                StockDisponibleTodosLosAlmacenes = 2
            };

            Assert.AreEqual(Brushes.Blue, linea.colorStock);
            StringAssert.Contains(linea.textoColorStock, "comprometido en otros pedidos");
        }

        [TestMethod]
        public void ColorStock_NiHayNiEstaPedido_DevuelveRojo()
        {
            var linea = new LineaPlantillaVenta
            {
                stockActualizado = true,
                cantidad = 10,
                cantidadDisponible = 2,
                cantidadPendienteRecibir = 3, // 5 + 3 = 8 < 10
                stock = 4,
                StockDisponibleTodosLosAlmacenes = 5
            };

            Assert.AreEqual(Brushes.Red, linea.colorStock);
            StringAssert.StartsWith(linea.textoColorStock, "Rojo:");
        }

        [TestMethod]
        public void TextoColorStock_SinStockLeido_DiceGris()
        {
            var linea = new LineaPlantillaVenta { stockActualizado = false, cantidad = 1 };

            StringAssert.StartsWith(linea.textoColorStock, "Gris:");
        }

        [TestMethod]
        public void TextoColorStock_SeNotificaConElColor()
        {
            var linea = new LineaPlantillaVenta();
            bool notificado = false;
            linea.PropertyChanged += (s, e) => notificado |= e.PropertyName == nameof(LineaPlantillaVenta.textoColorStock);

            linea.stockActualizado = true;

            Assert.IsTrue(notificado);
        }

        [TestMethod]
        public void ColorStock_IncluyeCantidadOferta_EnCalculo()
        {
            // Arrange
            var linea = new LineaPlantillaVenta
            {
                stockActualizado = true,
                cantidad = 5,
                cantidadOferta = 3, // Total necesario = 8
                cantidadDisponible = 6, // No suficiente para 8
                StockDisponibleTodosLosAlmacenes = 10 // Suficiente en total
            };

            // Act
            var color = linea.colorStock;

            // Assert
            Assert.AreEqual(Brushes.DeepPink, color); // No verde porque 6 < 8
        }

        #endregion

        #region colorEstado Tests

        // Issue #357: en la plantilla, 'estado' es el estado del PRODUCTO; estado=4 = a extinguir.
        // Debe mostrarse en púrpura, prevaleciendo sobre el color por histórico de ventas.
        [TestMethod]
        public void ColorEstado_ProductoAExtinguir_Estado4_DevuelvePurpura()
        {
            var linea = new LineaPlantillaVenta { estado = 4 };

            Assert.AreEqual(Brushes.Purple, linea.colorEstado);
        }

        #endregion

        #region stockActualizado PropertyChanged Tests

        [TestMethod]
        public void StockActualizado_AlCambiar_NotificaColorStock()
        {
            // Arrange
            var linea = new LineaPlantillaVenta
            {
                cantidad = 1,
                cantidadDisponible = 10,
                StockDisponibleTodosLosAlmacenes = 10
            };

            bool colorStockNotificado = false;
            linea.PropertyChanged += (sender, e) =>
            {
                if (e.PropertyName == nameof(LineaPlantillaVenta.colorStock))
                {
                    colorStockNotificado = true;
                }
            };

            // Act
            linea.stockActualizado = true;

            // Assert
            Assert.IsTrue(colorStockNotificado, "Deberia notificar cambio en colorStock");
        }

        [TestMethod]
        public void Cantidad_AlCambiar_NotificaColorStock()
        {
            // Arrange
            var linea = new LineaPlantillaVenta
            {
                stockActualizado = true,
                cantidadDisponible = 10
            };

            bool colorStockNotificado = false;
            linea.PropertyChanged += (sender, e) =>
            {
                if (e.PropertyName == nameof(LineaPlantillaVenta.colorStock))
                {
                    colorStockNotificado = true;
                }
            };

            // Act
            linea.cantidad = 5;

            // Assert
            Assert.IsTrue(colorStockNotificado, "Deberia notificar cambio en colorStock");
        }

        [TestMethod]
        public void CantidadOferta_AlCambiar_NotificaColorStock()
        {
            // Arrange
            var linea = new LineaPlantillaVenta
            {
                stockActualizado = true,
                cantidadDisponible = 10
            };

            bool colorStockNotificado = false;
            linea.PropertyChanged += (sender, e) =>
            {
                if (e.PropertyName == nameof(LineaPlantillaVenta.colorStock))
                {
                    colorStockNotificado = true;
                }
            };

            // Act
            linea.cantidadOferta = 2;

            // Assert
            Assert.IsTrue(colorStockNotificado, "Deberia notificar cambio en colorStock");
        }

        [TestMethod]
        public void CantidadDisponible_AlCambiar_NotificaColorStock()
        {
            // Arrange
            var linea = new LineaPlantillaVenta
            {
                stockActualizado = true,
                cantidad = 5
            };

            bool colorStockNotificado = false;
            linea.PropertyChanged += (sender, e) =>
            {
                if (e.PropertyName == nameof(LineaPlantillaVenta.colorStock))
                {
                    colorStockNotificado = true;
                }
            };

            // Act
            linea.cantidadDisponible = 10;

            // Assert
            Assert.IsTrue(colorStockNotificado, "Deberia notificar cambio en colorStock");
        }

        // Novedad 1215 (Sancho): al cambiar de almacén el disponible cambia y el grid tiene que repintar
        // también el texto de unidades y la marca de sobre pedido, no solo el color del stock.
        private static System.Collections.Generic.HashSet<string> Notificadas(LineaPlantillaVenta linea)
        {
            var notificadas = new System.Collections.Generic.HashSet<string>();
            linea.PropertyChanged += (sender, e) => notificadas.Add(e.PropertyName);
            return notificadas;
        }

        [TestMethod]
        public void CantidadDisponible_AlCambiar_NotificaLasPropiedadesQueDependenDeEl()
        {
            var linea = new LineaPlantillaVenta { stockActualizado = true, cantidad = 5, estado = 1, cantidadDisponible = 10 };
            var notificadas = Notificadas(linea);

            linea.cantidadDisponible = 2;

            Assert.IsTrue(notificadas.Contains(nameof(LineaPlantillaVenta.textoUnidadesDisponibles)));
            Assert.IsTrue(notificadas.Contains(nameof(LineaPlantillaVenta.esSobrePedido)));
            Assert.IsTrue(notificadas.Contains(nameof(LineaPlantillaVenta.colorSobrePedido)));
            Assert.IsTrue(notificadas.Contains(nameof(LineaPlantillaVenta.stockTotalTodosAlmacenes)));
            Assert.IsTrue(linea.esSobrePedido, "Con 2 disponibles no llegan las 5");
        }

        [TestMethod]
        public void StockActualizado_AlCambiar_NotificaLasPropiedadesQueDependenDeEl()
        {
            var linea = new LineaPlantillaVenta { cantidad = 1, cantidadDisponible = 10, StockDisponibleTodosLosAlmacenes = 10 };
            var notificadas = Notificadas(linea);

            linea.stockActualizado = true;

            Assert.IsTrue(notificadas.Contains(nameof(LineaPlantillaVenta.colorSobrePedido)));
            Assert.IsTrue(notificadas.Contains(nameof(LineaPlantillaVenta.esSobrePedido)));
            Assert.IsTrue(notificadas.Contains(nameof(LineaPlantillaVenta.textoUnidadesDisponibles)));
        }

        #endregion

        #region baseImponible Tests

        [TestMethod]
        public void BaseImponible_SinDescuento_CalculaCorrectamente()
        {
            // Arrange
            var linea = new LineaPlantillaVenta
            {
                cantidad = 3,
                precio = 10.00M,
                descuento = 0M
            };

            // Act
            decimal baseImponible = linea.baseImponible;

            // Assert
            Assert.AreEqual(30.00M, baseImponible);
        }

        [TestMethod]
        public void BaseImponible_ConDescuento_CalculaCorrectamente()
        {
            // Arrange - Ejemplo de Issue #242/#243
            var linea = new LineaPlantillaVenta
            {
                cantidad = 1,
                precio = 4.50M,
                descuento = 0.35M
            };

            // Act
            decimal baseImponible = linea.baseImponible;

            // Assert
            // Bruto = 1 * 4.50 = 4.50
            // ImporteDto = ROUND(4.50 * 0.35, 2) = ROUND(1.575, 2) = 1.58
            // BaseImponible = ROUND(4.50, 2) - 1.58 = 4.50 - 1.58 = 2.92
            Assert.AreEqual(2.92M, baseImponible);
        }

        [TestMethod]
        public void BaseImponible_Precio_AlCambiar_NotificaBaseImponible()
        {
            // Arrange
            var linea = new LineaPlantillaVenta { cantidad = 1 };

            bool baseImponibleNotificado = false;
            linea.PropertyChanged += (sender, e) =>
            {
                if (e.PropertyName == nameof(LineaPlantillaVenta.baseImponible))
                {
                    baseImponibleNotificado = true;
                }
            };

            // Act
            linea.precio = 10.00M;

            // Assert
            Assert.IsTrue(baseImponibleNotificado);
        }

        [TestMethod]
        public void BaseImponible_Descuento_AlCambiar_NotificaBaseImponible()
        {
            // Arrange
            var linea = new LineaPlantillaVenta { cantidad = 1, precio = 10M };

            bool baseImponibleNotificado = false;
            linea.PropertyChanged += (sender, e) =>
            {
                if (e.PropertyName == nameof(LineaPlantillaVenta.baseImponible))
                {
                    baseImponibleNotificado = true;
                }
            };

            // Act
            linea.descuento = 0.10M;

            // Assert
            Assert.IsTrue(baseImponibleNotificado);
        }

        #endregion

        #region cantidadOferta / puedeEditarCantidadOferta (Nesto#401)

        // Nesto#401: el campo cantidad oferta se quedaba inactivo (IsEnabled bindeaba la ficha)
        // y no había forma de quitar una oferta ya puesta. Además, poner una oferta inicializaba
        // aplicarDescuentoFicha a False si aún era null (el setter público de aplicarDescuento
        // la inicializa con el primer valor que recibe), corrompiéndola al recargar borradores
        // (Json.NET asigna cantidadOferta ANTES que la ficha, por orden de declaración).

        [TestMethod]
        public void CantidadOferta_PonerOfertaConFichaNull_NoInicializaLaFicha()
        {
            var linea = new LineaPlantillaVenta();

            linea.cantidadOferta = 1;

            Assert.IsNull(linea.aplicarDescuentoFicha,
                "Poner una oferta no debe inicializar la ficha con un valor derivado");
            Assert.IsFalse(linea.aplicarDescuento, "Oferta y descuento no se suman");
        }

        [TestMethod]
        public void PuedeEditarCantidadOferta_ConOfertaPuesta_SiempreEditable()
        {
            // Un producto sin descuento de ficha PUEDE llevar una oferta autorizada (OfertasPermitidas):
            // quitar o reducir esa oferta debe estar siempre permitido (la validación del servidor manda).
            var linea = new LineaPlantillaVenta { aplicarDescuentoFicha = false, cantidadOferta = 1 };

            Assert.IsTrue(linea.puedeEditarCantidadOferta,
                "Con oferta puesta el control debe estar activo aunque la ficha no admita descuentos");
        }

        [TestMethod]
        public void PuedeEditarCantidadOferta_SinOferta_SegunLaFicha()
        {
            Assert.IsFalse(new LineaPlantillaVenta { aplicarDescuentoFicha = false }.puedeEditarCantidadOferta);
            Assert.IsFalse(new LineaPlantillaVenta().puedeEditarCantidadOferta, "Ficha null sin oferta: no editable");
            Assert.IsTrue(new LineaPlantillaVenta { aplicarDescuentoFicha = true }.puedeEditarCantidadOferta);
        }

        [TestMethod]
        public void CantidadOferta_QuitarLaOferta_RestauraElDescuentoDeLaFicha()
        {
            var linea = new LineaPlantillaVenta { aplicarDescuento = true }; // inicializa ficha = true
            linea.cantidadOferta = 2;
            Assert.IsFalse(linea.aplicarDescuento);

            linea.cantidadOferta = 0;

            Assert.IsTrue(linea.aplicarDescuento, "Al quitar la oferta vuelve el descuento de ficha");
            Assert.IsTrue(linea.aplicarDescuentoFicha.Value, "La ficha no se toca en todo el ciclo");
        }

        [TestMethod]
        public void CantidadOferta_DeserializarBorradorConOfertaAntesDeLaFicha_LaFichaDelJsonPrevalece()
        {
            // Orden REAL de las propiedades en el JSON del borrador (caso 27593, cliente 9471):
            // cantidadOferta llega ANTES que aplicarDescuento/aplicarDescuentoFicha. Antes del fix,
            // el setter de cantidadOferta inicializaba la ficha a False vía el setter público de
            // aplicarDescuento.
            string json = "{\"producto\":\"27593\",\"cantidad\":0,\"cantidadOferta\":1," +
                "\"aplicarDescuento\":false,\"aplicarDescuentoFicha\":true}";

            var linea = Newtonsoft.Json.JsonConvert.DeserializeObject<LineaPlantillaVenta>(json);

            Assert.IsTrue(linea.aplicarDescuentoFicha.Value, "La ficha del JSON debe prevalecer");
            Assert.IsTrue(linea.puedeEditarCantidadOferta);
        }

        [TestMethod]
        public void CantidadOferta_DeserializarBorradorViejoConFichaCorrupta_SePuedeQuitarLaOferta()
        {
            // Borradores guardados ANTES del fix llevan la ficha ya corrompida a false. El control
            // debe quedar editable igualmente (cantidadOferta > 0) para poder quitar la oferta.
            string json = "{\"producto\":\"27593\",\"cantidad\":0,\"cantidadOferta\":1," +
                "\"aplicarDescuento\":false,\"aplicarDescuentoFicha\":false}";

            var linea = Newtonsoft.Json.JsonConvert.DeserializeObject<LineaPlantillaVenta>(json);

            Assert.IsTrue(linea.puedeEditarCantidadOferta,
                "Con oferta puesta siempre se puede editar, aunque el borrador viejo traiga la ficha corrupta");
        }

        #endregion
    }
}

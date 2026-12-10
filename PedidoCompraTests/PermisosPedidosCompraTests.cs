using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Modulos.PedidoCompra;
using System;
using System.Linq;

namespace PedidoCompraTests
{
    /// <summary>Carlos 10/12/26: el botón de pedidos de compra lo ven Compras, Administración, Dirección e Informática; Almacén ya no.</summary>
    [TestClass]
    public class PermisosPedidosCompraTests
    {
        private static IConfiguracion EnGrupos(params string[] grupos)
        {
            IConfiguracion configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.UsuarioEnGrupo(A<string>._))
                .ReturnsLazily((string g) => grupos.Contains(g, StringComparer.OrdinalIgnoreCase));
            return configuracion;
        }

        [TestMethod]
        public void LoVen_Compras_Administracion_Direccion_EInformatica()
        {
            Assert.IsTrue(PermisosPedidosCompra.PuedeVerPedidosCompra(EnGrupos(Constantes.GruposSeguridad.COMPRAS)));
            Assert.IsTrue(PermisosPedidosCompra.PuedeVerPedidosCompra(EnGrupos(Constantes.GruposSeguridad.ADMINISTRACION)));
            Assert.IsTrue(PermisosPedidosCompra.PuedeVerPedidosCompra(EnGrupos(Constantes.GruposSeguridad.DIRECCION)));
            Assert.IsTrue(PermisosPedidosCompra.PuedeVerPedidosCompra(EnGrupos(Constantes.GruposSeguridad.INFORMATICA)));
        }

        [TestMethod]
        public void Almacen_YaNoLoVe()
        {
            Assert.IsFalse(PermisosPedidosCompra.PuedeVerPedidosCompra(EnGrupos(Constantes.GruposSeguridad.ALMACEN)));
        }

        [TestMethod]
        public void SinGruposOSinConfiguracion_NoLoVe()
        {
            Assert.IsFalse(PermisosPedidosCompra.PuedeVerPedidosCompra(EnGrupos()));
            Assert.IsFalse(PermisosPedidosCompra.PuedeVerPedidosCompra(null));
        }

        [TestMethod]
        public void ComprasSeConsultaAlFinal_SoloSiNoEstaEnLosQueYaEstanEnCache()
        {
            IConfiguracion direccion = EnGrupos(Constantes.GruposSeguridad.DIRECCION);

            Assert.IsTrue(PermisosPedidosCompra.PuedeVerPedidosCompra(direccion));
            A.CallTo(() => direccion.UsuarioEnGrupo(Constantes.GruposSeguridad.COMPRAS)).MustNotHaveHappened();
        }
    }
}

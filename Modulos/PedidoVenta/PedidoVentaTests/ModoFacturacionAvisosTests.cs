using CommunityToolkit.Mvvm.Messaging;
using ControlesUsuario.Dialogs;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Models;
using Nesto.Modulos.PedidoVenta;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace PedidoVentaTests
{
    /// <summary>
    /// NestoAPI#926 (incidencia 1685, 15/12/26): el PUT del pedido trae dos avisos del modo de facturación y el usuario tiene que
    /// enterarse siempre. «ModoFacturacionPorPlazos» (la API lo ha pasado a «Al completar el pedido») va como notificación con el
    /// título «Facturación del pedido»; «ModoFacturacionNoGuardado» (el modo que ha quedado no es el que se pidió) va como error.
    /// El Mensaje de la API, tal cual. Los tipos que no se conocen siguen sin enseñarse.
    /// </summary>
    [TestClass]
    public class ModoFacturacionAvisosTests
    {
        internal const string MENSAJE_POR_PLAZOS = "La facturación del pedido ha quedado en «Al completar el pedido» y no en «Por entregas»: " +
            "los plazos de pago no son los de la ficha del cliente, así que el pedido se factura de una vez.";
        internal const string MENSAJE_NO_GUARDADO = "La facturación del pedido ha quedado en «Por entregas», no en «Al completar el pedido» como se pidió. " +
            "Revise el pedido y avise a Informática.";

        internal static List<AvisoPedidoModel> Avisos(params (string tipo, string mensaje)[] avisos)
        {
            var lista = new List<AvisoPedidoModel>();
            foreach (var (tipo, mensaje) in avisos)
            {
                lista.Add(new AvisoPedidoModel { Tipo = tipo, Mensaje = mensaje });
            }
            return lista;
        }

        #region La función compartida

        [TestMethod]
        public void PorPlazos_SeNotificaConSuTituloYElMensajeTalCual()
        {
            var notificados = new List<string>();
            var errores = new List<string>();

            AvisoPedidoModel.MostrarModoFacturacion(Avisos((AvisoPedidoModel.TIPO_MODO_FACTURACION_POR_PLAZOS, MENSAJE_POR_PLAZOS)),
                (t, m) => notificados.Add(t + "|" + m), (t, m) => errores.Add(t + "|" + m));

            CollectionAssert.AreEqual(new[] { "Facturación del pedido|" + MENSAJE_POR_PLAZOS }, notificados);
            Assert.AreEqual(0, errores.Count);
        }

        [TestMethod]
        public void NoGuardado_VaComoError()
        {
            var notificados = new List<string>();
            var errores = new List<string>();

            AvisoPedidoModel.MostrarModoFacturacion(Avisos((AvisoPedidoModel.TIPO_MODO_FACTURACION_NO_GUARDADO, MENSAJE_NO_GUARDADO)),
                (t, m) => notificados.Add(t + "|" + m), (t, m) => errores.Add(t + "|" + m));

            Assert.AreEqual(0, notificados.Count);
            CollectionAssert.AreEqual(new[] { "Facturación del pedido|" + MENSAJE_NO_GUARDADO }, errores);
        }

        [TestMethod]
        public void TipoDesconocidoSinMensajeOListaNula_NoSeEnsenaNada()
        {
            var vistos = new List<string>();
            Action<string, string> apuntar = (t, m) => vistos.Add(m);

            AvisoPedidoModel.MostrarModoFacturacion(Avisos(("ModoFacturacionOtraCosa", "No se debe ver"),
                (AvisoPedidoModel.TIPO_MODO_FACTURACION_POR_PLAZOS, " ")), apuntar, apuntar);
            AvisoPedidoModel.MostrarModoFacturacion(new List<AvisoPedidoModel> { null }, apuntar, apuntar);
            AvisoPedidoModel.MostrarModoFacturacion(null, apuntar, apuntar);
            AvisoPedidoModel.MostrarModoFacturacion((IEnumerable<AvisoPedidoModel>)null, (IServicioDialogos)null);
            AvisoPedidoModel.MostrarModoFacturacion(Avisos((AvisoPedidoModel.TIPO_MODO_FACTURACION_POR_PLAZOS, MENSAJE_POR_PLAZOS)), null, null);

            Assert.AreEqual(0, vistos.Count);
        }

        [TestMethod]
        public void ConLosDialogos_NotificacionConTituloYErrorConElTituloDelante()
        {
            IServicioDialogos dialogos = A.Fake<IServicioDialogos>();

            AvisoPedidoModel.MostrarModoFacturacion(Avisos((AvisoPedidoModel.TIPO_MODO_FACTURACION_POR_PLAZOS, MENSAJE_POR_PLAZOS),
                (AvisoPedidoModel.TIPO_MODO_FACTURACION_NO_GUARDADO, MENSAJE_NO_GUARDADO)), dialogos);

            A.CallTo(() => dialogos.ShowNotification("Facturación del pedido", MENSAJE_POR_PLAZOS)).MustHaveHappenedOnceExactly();
            A.CallTo(() => dialogos.ShowError("Facturación del pedido:" + Environment.NewLine + MENSAJE_NO_GUARDADO)).MustHaveHappenedOnceExactly();
        }

        #endregion

        #region El detalle del pedido

        private static PedidoVentaDTO Pedido() => new PedidoVentaDTO
        {
            empresa = "1",
            numero = 933207,
            cliente = "6316",
            contacto = "0",
            formaPago = "RCB",
            plazosPago = "1/30",
            Lineas = new List<LineaPedidoVentaDTO>
            {
                new LineaPedidoVentaDTO { id = 1, Producto = "45929", Cantidad = 5, almacen = "ALG", tipoLinea = 1, fechaEntrega = DateTime.Today }
            }
        };

        private static DetallePedidoViewModel Vm(IPedidoVentaService servicio, IServicioDialogos dialogos)
        {
            var vm = new DetallePedidoViewModel(A.Fake<IServicioNavegacion>(), A.Fake<IConfiguracion>(), servicio, new WeakReferenceMessenger(),
                dialogos, A.Fake<IAbridorPedidos>(), A.Fake<IServicioAutenticacion>());
            vm.pedido = new PedidoVentaWrapper(Pedido());
            vm.MarcarComoGuardado();
            return vm;
        }

        [TestMethod]
        public async Task Detalle_ProcesarAvisos_EnsenaLosDosYNoElDesconocido()
        {
            IServicioDialogos dialogos = A.Fake<IServicioDialogos>();
            DetallePedidoViewModel vm = Vm(A.Fake<IPedidoVentaService>(), dialogos);

            await vm.ProcesarAvisosModificacion(Avisos((AvisoPedidoModel.TIPO_MODO_FACTURACION_POR_PLAZOS, MENSAJE_POR_PLAZOS),
                (AvisoPedidoModel.TIPO_MODO_FACTURACION_NO_GUARDADO, MENSAJE_NO_GUARDADO),
                ("TipoQueNestoNoConoce", "No se debe ver")));

            A.CallTo(() => dialogos.ShowNotification("Facturación del pedido", MENSAJE_POR_PLAZOS)).MustHaveHappenedOnceExactly();
            A.CallTo(() => dialogos.ShowError("Facturación del pedido:" + Environment.NewLine + MENSAJE_NO_GUARDADO)).MustHaveHappenedOnceExactly();
            A.CallTo(() => dialogos.ShowNotification(A<string>._, "No se debe ver")).MustNotHaveHappened();
            A.CallTo(() => dialogos.ShowError(A<string>.That.Contains("No se debe ver"))).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Detalle_ProcesarAvisos_ListaNula_NoEnsenaNada()
        {
            IServicioDialogos dialogos = A.Fake<IServicioDialogos>();
            DetallePedidoViewModel vm = Vm(A.Fake<IPedidoVentaService>(), dialogos);

            await vm.ProcesarAvisosModificacion(null);

            A.CallTo(dialogos).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Detalle_AlModificar_ElAvisoDelPutSeEnsena()
        {
            IPedidoVentaService servicio = A.Fake<IPedidoVentaService>();
            A.CallTo(() => servicio.modificarPedido(A<PedidoVentaDTO>._))
                .Returns(Task.FromResult(Avisos((AvisoPedidoModel.TIPO_MODO_FACTURACION_POR_PLAZOS, MENSAJE_POR_PLAZOS))));
            IServicioDialogos dialogos = A.Fake<IServicioDialogos>();
            DetallePedidoViewModel vm = Vm(servicio, dialogos);
            vm.pedido.Model.plazosPago = "2/60";

            await vm.ModificarPedidoAsync();

            A.CallTo(() => servicio.modificarPedido(A<PedidoVentaDTO>._)).MustHaveHappened();
            A.CallTo(() => dialogos.ShowNotification("Facturación del pedido", MENSAJE_POR_PLAZOS)).MustHaveHappenedOnceExactly();
        }

        #endregion
    }
}

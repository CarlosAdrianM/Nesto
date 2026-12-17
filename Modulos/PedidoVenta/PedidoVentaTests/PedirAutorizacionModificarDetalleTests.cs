using CommunityToolkit.Mvvm.Messaging;
using ControlesUsuario.Dialogs;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Models;
using Nesto.Modulos.Cliente;
using Nesto.Modulos.PedidoVenta;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Threading.Tasks;

namespace PedidoVentaTests
{
    /// <summary>
    /// 17/12/26: al MODIFICAR un pedido desde el detalle, quien no puede guardarlo «de todos modos» puede pedir autorización de los
    /// cambios (el mismo núcleo que la plantilla). No se guarda nada y la pantalla se queda con lo tecleado.
    /// </summary>
    [TestClass]
    public class PedirAutorizacionModificarDetalleTests
    {
        private const string MOTIVO = "No se encuentra autorizado el descuento del 30 % en el producto 38093";

        private static PedidoVentaDTO Pedido() => new PedidoVentaDTO
        {
            empresa = "1",
            numero = 930001,
            cliente = "2858",
            contacto = "0",
            Version = "0123456789abcdef0123456789abcdef",
            Lineas = new List<LineaPedidoVentaDTO>
            {
                new LineaPedidoVentaDTO { id = 1, Producto = "38093", Cantidad = 2, DescuentoLinea = 0.3M, almacen = "ALG", tipoLinea = 1, fechaEntrega = DateTime.Today }
            }
        };

        private static (DetallePedidoViewModel vm, IPedidoVentaService servicio, IServicioDialogos dialogos, IServicioAutorizacionesPedido autorizaciones) Preparar(bool puedeOmitir)
        {
            IPedidoVentaService servicio = A.Fake<IPedidoVentaService>();
            A.CallTo(() => servicio.modificarPedido(A<PedidoVentaDTO>._)).ThrowsAsync(new ValidationException(MOTIVO));
            IServicioDialogos dialogos = A.Fake<IServicioDialogos>();
            A.CallTo(() => dialogos.ShowDialog(ServicioDialogosBase.ConfirmationDialog, A<ParametrosDialogo>._, A<Action<ResultadoDialogo>>._))
                .Invokes((string _, ParametrosDialogo p, Action<ResultadoDialogo> cb) => cb(new ResultadoDialogo(ResultadoBoton.OK)));
            A.CallTo(() => dialogos.GetText(A<string>._, A<string>._)).Returns("Lo hablé con Carlos");
            IConfiguracion configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION)).Returns(puedeOmitir);
            IServicioAutorizacionesPedido autorizaciones = A.Fake<IServicioAutorizacionesPedido>();
            A.CallTo(() => autorizaciones.Pedir(A<PedidoVentaDTO>._, A<string>._))
                .Returns(new AutorizacionPedidoModel { Id = 5, PedidoExistente = 930001, Destinatarios = new List<string> { "Alfredo" } });
            var vm = new DetallePedidoViewModel(A.Fake<IServicioNavegacion>(), configuracion, servicio, new WeakReferenceMessenger(),
                dialogos, A.Fake<IAbridorPedidos>(), A.Fake<IServicioAutenticacion>());
            vm.pedido = new PedidoVentaWrapper(Pedido());
            vm.MarcarComoGuardado();
            vm.ServicioAutorizacionesPedido = autorizaciones;
            return (vm, servicio, dialogos, autorizaciones);
        }

        [TestMethod]
        public async Task SinPermiso_OfrecePedirAutorizacion_ConElPedidoYSuNumero_SinErrores()
        {
            var (vm, servicio, dialogos, autorizaciones) = Preparar(puedeOmitir: false);

            await vm.ModificarPedidoAsync();

            A.CallTo(() => autorizaciones.Pedir(A<PedidoVentaDTO>.That.Matches(p => p.numero == 930001 && p.Version == "0123456789abcdef0123456789abcdef"
                && p.Lineas.Any(l => l.Producto == "38093")), "Lo hablé con Carlos")).MustHaveHappenedOnceExactly();
            A.CallTo(() => dialogos.ShowNotification(SolicitudAutorizacionPedido.TITULO_PEDIR, A<string>.That.Contains("Alfredo"))).MustHaveHappenedOnceExactly();
            A.CallTo(() => dialogos.ShowError(A<string>._)).MustNotHaveHappened();
            A.CallTo(() => servicio.modificarPedido(A<PedidoVentaDTO>._)).MustHaveHappenedOnceExactly();
            Assert.AreEqual(0.3M, vm.pedido.Model.Lineas.Single().DescuentoLinea, "lo tecleado sigue en pantalla");
            Assert.IsFalse(vm.pedido.Model.CreadoSinPasarValidacion);
        }

        [TestMethod]
        public async Task ConPermiso_LaPreguntaDeSiempre_YNoPideAutorizacion()
        {
            var (vm, _, dialogos, autorizaciones) = Preparar(puedeOmitir: true);
            A.CallTo(() => dialogos.ShowConfirmationAsync(A<string>._, A<string>._)).Returns(Task.FromResult(false));

            await vm.ModificarPedidoAsync();

            A.CallTo(() => dialogos.ShowConfirmationAsync("Pedido no válido", A<string>.That.Contains("¿Desea modificarlo de todos modos?"))).MustHaveHappenedOnceExactly();
            A.CallTo(() => autorizaciones.Pedir(A<PedidoVentaDTO>._, A<string>._)).MustNotHaveHappened();
        }
    }
}

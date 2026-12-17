using CommunityToolkit.Mvvm.Messaging;
using ControlesUsuario.Dialogs;
using ControlesUsuario.Models;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Models;
using Nesto.Modulos.Cliente;
using Nesto.Modulos.PedidoVenta;
using Nesto.Modulos.PlantillaVenta;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel.DataAnnotations;
using System.Reflection;
using System.Threading.Tasks;

namespace PlantillaVentaTests
{
    /// <summary>
    /// 17/12/26: «Modificar con plantilla» un pedido que no pasa la validación: quien no puede modificarlo «de todos modos» puede pedir
    /// autorización de los cambios. No se guarda nada, no se cierra la plantilla y sigue editando el mismo pedido.
    /// </summary>
    [TestClass]
    public class PedirAutorizacionModificarPlantillaTests
    {
        private const string MOTIVO = "No se encuentra autorizado el descuento del 20 % en el producto 45383";

        private IPedidoVentaService _pedidosVenta;
        private IPlantillaVentaService _servicio;
        private IServicioDialogos _dialogos;
        private IServicioNavegacion _navegacion;
        private IAbridorPedidos _abridorPedidos;
        private IConfiguracion _configuracion;
        private IServicioAutorizacionesPedido _autorizaciones;

        [TestInitialize]
        public void Setup()
        {
            _pedidosVenta = A.Fake<IPedidoVentaService>();
            _servicio = A.Fake<IPlantillaVentaService>();
            _dialogos = A.Fake<IServicioDialogos>();
            _navegacion = A.Fake<IServicioNavegacion>();
            _abridorPedidos = A.Fake<IAbridorPedidos>();
            _configuracion = A.Fake<IConfiguracion>();
            _autorizaciones = A.Fake<IServicioAutorizacionesPedido>();
            A.CallTo(() => _configuracion.servidorAPI).Returns("http://127.0.0.1:9/api/");
            A.CallTo(() => _configuracion.LeerParametroSync(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.AlmacenRuta)).Returns("ALG");
            A.CallTo(() => _servicio.ConsultarAvisoCondicionesCampana(A<PedidoVentaDTO>._))
                .Returns(Task.FromResult(new AvisoCondicionesCampanaRespuesta { Avisar = false }));
            A.CallTo(() => _servicio.CargarPedidoParaPlantilla("1", 930001)).Returns(Task.FromResult(new PedidoParaPlantillaModel
            {
                ModoServicio = ModosServicio.POR_DEFECTO,
                ServirJunto = false,
                Lineas = new List<LineaParaPlantillaModel>()
            }));
            A.CallTo(() => _pedidosVenta.modificarPedido(A<PedidoVentaDTO>._)).ThrowsAsync(new ValidationException(MOTIVO));
            A.CallTo(() => _dialogos.ShowDialog(ServicioDialogosBase.ConfirmationDialog, A<ParametrosDialogo>._, A<Action<ResultadoDialogo>>._))
                .Invokes((string _, ParametrosDialogo p, Action<ResultadoDialogo> cb) => cb(new ResultadoDialogo(ResultadoBoton.OK)));
            A.CallTo(() => _dialogos.GetText(A<string>._, A<string>._)).Returns("Lo hablé con Carlos");
            A.CallTo(() => _autorizaciones.Pedir(A<PedidoVentaDTO>._, A<string>._))
                .Returns(new AutorizacionPedidoModel { Id = 4, PedidoExistente = 930001, Destinatarios = new List<string> { "Alfredo" } });
        }

        private PlantillaVentaViewModel ModificandoElPedido()
        {
            var vm = new PlantillaVentaViewModel(_abridorPedidos, _navegacion, _configuracion, _servicio,
                new WeakReferenceMessenger(), _dialogos, _pedidosVenta, A.Fake<IBorradorPlantillaVentaService>(), A.Fake<IServicioAutenticacion>());
            vm.ServicioAutorizacionesPedido = _autorizaciones;
            vm.ListaFiltrableProductos.ListaOriginal = new ObservableCollection<IFiltrableItem>();
            vm._clienteSeleccionado = new ClienteJson { empresa = "1", cliente = "9238", contacto = "0", iva = "G21", cifNif = "12345678A" };
            vm.FormaPagoSeleccionada = new FormaPago { formaPago = "RCB" };
            typeof(PlantillaVentaViewModel).GetField("_plazoPagoSeleccionado", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(vm, new PlazosPago { plazoPago = "1/30" });
            vm.Estado.PlazosPago = "1/30";
            vm.formaVentaSeleccionada = 1;
            vm.almacenSeleccionado = new Sede { Codigo = "ALG", Nombre = "Algete" };
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta { producto = "45383", texto = "TRIPLE GLOW", cantidad = 1, precio = 219.5M, grupo = "COS", iva = "G21" });
            vm.NumeroPedidoEnEdicion = 930001;
            return vm;
        }

        [TestMethod]
        public async Task SinPermiso_PideAutorizacionDeLosCambios_YSigueEditandoElPedido()
        {
            var vm = ModificandoElPedido();

            await vm.CrearPedidoAsync();

            A.CallTo(() => _autorizaciones.Pedir(A<PedidoVentaDTO>.That.Matches(p => p.numero == 930001), "Lo hablé con Carlos")).MustHaveHappenedOnceExactly();
            A.CallTo(() => _dialogos.ShowNotification(SolicitudAutorizacionPedido.TITULO_PEDIR, A<string>.That.Contains("Alfredo"))).MustHaveHappenedOnceExactly();
            A.CallTo(() => _dialogos.ShowError(A<string>._)).MustNotHaveHappened();
            A.CallTo(() => _pedidosVenta.modificarPedido(A<PedidoVentaDTO>._)).MustHaveHappenedOnceExactly();
            Assert.AreEqual(930001, vm.NumeroPedidoEnEdicion, "sigue editando el mismo pedido");
            A.CallTo(() => _navegacion.CerrarVistaActiva(A<string>._)).MustNotHaveHappened();
            A.CallTo(() => _abridorPedidos.AbrirRecienGrabado(A<string>._, A<int>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task ConPermiso_LaPreguntaDeSiempre_YNoPideAutorizacion()
        {
            A.CallTo(() => _configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION)).Returns(true);
            A.CallTo(() => _dialogos.ShowConfirmationAsync(A<string>._, A<string>._)).Returns(Task.FromResult(false));
            var vm = ModificandoElPedido();

            await vm.CrearPedidoAsync();

            A.CallTo(() => _dialogos.ShowConfirmationAsync("Pedido no válido", A<string>.That.Contains("¿Desea modificarlo de todos modos?"))).MustHaveHappenedOnceExactly();
            A.CallTo(() => _autorizaciones.Pedir(A<PedidoVentaDTO>._, A<string>._)).MustNotHaveHappened();
        }
    }
}

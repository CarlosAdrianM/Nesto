using CommunityToolkit.Mvvm.Messaging;
using ControlesUsuario.Dialogs;
using ControlesUsuario.Models;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Models;
using Nesto.Modulos.PedidoVenta;
using Nesto.Modulos.PlantillaVenta;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Reflection;
using System.Threading.Tasks;

namespace PlantillaVentaTests
{
    /// <summary>
    /// NestoAPI#926 (incidencia 1685, 15/12/26): al MODIFICAR un pedido con la plantilla, los avisos del modo de facturación del PUT
    /// se enseñan como en el detalle: «ModoFacturacionPorPlazos» como notificación y «ModoFacturacionNoGuardado» como error, los dos
    /// con «Facturación del pedido» y el Mensaje de la API tal cual. Un tipo desconocido sigue sin enseñarse; sin avisos, nada.
    /// </summary>
    [TestClass]
    public class ModoFacturacionAvisosPlantillaTests
    {
        private const string MENSAJE_POR_PLAZOS = "La facturación del pedido ha quedado en «Al completar el pedido» y no en «Por entregas»: " +
            "los plazos de pago no son los de la ficha del cliente, así que el pedido se factura de una vez.";
        private const string MENSAJE_NO_GUARDADO = "La facturación del pedido ha quedado en «Por entregas», no en «Al completar el pedido» como se pidió.";

        private IPedidoVentaService _pedidosVenta;
        private IPlantillaVentaService _servicio;
        private IServicioDialogos _dialogos;

        [TestInitialize]
        public void Setup()
        {
            _pedidosVenta = A.Fake<IPedidoVentaService>();
            _servicio = A.Fake<IPlantillaVentaService>();
            _dialogos = A.Fake<IServicioDialogos>();
            A.CallTo(() => _servicio.ConsultarAvisoCondicionesCampana(A<PedidoVentaDTO>._))
                .Returns(Task.FromResult(new AvisoCondicionesCampanaRespuesta { Avisar = false }));
        }

        /// <summary>Plantilla modificando el pedido 933207 (sin cambios que hagan preguntar) y el PUT que devuelve <paramref name="avisos"/>.</summary>
        private PlantillaVentaViewModel ModificandoConAvisos(List<AvisoPedidoModel> avisos)
        {
            IConfiguracion configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.servidorAPI).Returns("http://127.0.0.1:9/api/");
            A.CallTo(() => configuracion.LeerParametroSync(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.AlmacenRuta)).Returns("ALG");
            var vm = new PlantillaVentaViewModel(A.Fake<IAbridorPedidos>(), A.Fake<IServicioNavegacion>(), configuracion, _servicio,
                new WeakReferenceMessenger(), _dialogos, _pedidosVenta, A.Fake<IBorradorPlantillaVentaService>(),
                A.Fake<IServicioAutenticacion>());
            vm.ListaFiltrableProductos.ListaOriginal = new ObservableCollection<IFiltrableItem>();
            vm._clienteSeleccionado = new ClienteJson { empresa = "1", cliente = "9238", contacto = "0", iva = "G21", cifNif = "12345678A" };
            vm.FormaPagoSeleccionada = new FormaPago { formaPago = "TRN" };
            typeof(PlantillaVentaViewModel).GetField("_plazoPagoSeleccionado", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(vm, new PlazosPago { plazoPago = "1/30" });
            vm.Estado.PlazosPago = "1/30";
            vm.formaVentaSeleccionada = 1;
            vm.almacenSeleccionado = new Sede { Codigo = "ALG", Nombre = "Algete" };
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta
            {
                producto = "45383", texto = "TRIPLE GLOW", cantidad = 1, precio = 219.5M, grupo = "COS", iva = "G21", idLineaPedido = 11
            });
            vm.NumeroPedidoEnEdicion = 933207;
            A.CallTo(() => _servicio.CargarPedidoParaPlantilla("1", 933207)).Returns(Task.FromResult(new PedidoParaPlantillaModel
            {
                FormaPago = "TRN",
                PlazosPago = "1/30",
                Lineas = new List<LineaParaPlantillaModel> { new LineaParaPlantillaModel { IdLineaPago = 11, Producto = "45383", Cantidad = 1 } }
            }));
            A.CallTo(() => _pedidosVenta.modificarPedido(A<PedidoVentaDTO>._)).Returns(Task.FromResult(avisos));
            return vm;
        }

        [TestMethod]
        public async Task Modificar_ConLosDosAvisosYUnoDesconocido_SeEnsenanLosDos()
        {
            var vm = ModificandoConAvisos(new List<AvisoPedidoModel>
            {
                new AvisoPedidoModel { Tipo = AvisoPedidoModel.TIPO_MODO_FACTURACION_POR_PLAZOS, Mensaje = MENSAJE_POR_PLAZOS },
                new AvisoPedidoModel { Tipo = AvisoPedidoModel.TIPO_MODO_FACTURACION_NO_GUARDADO, Mensaje = MENSAJE_NO_GUARDADO },
                new AvisoPedidoModel { Tipo = "TipoQueNestoNoConoce", Mensaje = "No se debe ver" }
            });

            await vm.CrearPedidoAsync();

            A.CallTo(() => _pedidosVenta.modificarPedido(A<PedidoVentaDTO>._)).MustHaveHappenedOnceExactly();
            A.CallTo(() => _dialogos.ShowNotification("Facturación del pedido", MENSAJE_POR_PLAZOS)).MustHaveHappenedOnceExactly();
            A.CallTo(() => _dialogos.ShowError("Facturación del pedido:" + Environment.NewLine + MENSAJE_NO_GUARDADO)).MustHaveHappenedOnceExactly();
            A.CallTo(() => _dialogos.ShowNotification(A<string>._, "No se debe ver")).MustNotHaveHappened();
            A.CallTo(() => _dialogos.ShowError(A<string>.That.Contains("No se debe ver"))).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Modificar_SinAvisos_NoSeEnsenaNadaDeLaFacturacion()
        {
            var vm = ModificandoConAvisos(null);

            await vm.CrearPedidoAsync();

            A.CallTo(() => _pedidosVenta.modificarPedido(A<PedidoVentaDTO>._)).MustHaveHappenedOnceExactly();
            A.CallTo(() => _dialogos.ShowNotification("Facturación del pedido", A<string>._)).MustNotHaveHappened();
            A.CallTo(() => _dialogos.ShowError(A<string>.That.Contains("Facturación del pedido"))).MustNotHaveHappened();
        }
    }
}

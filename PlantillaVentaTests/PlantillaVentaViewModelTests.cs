using ControlesUsuario.Models;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Events;
using Nesto.Infrastructure.Shared;
using Nesto.Modulos.PedidoVenta;
using Nesto.Modulos.PlantillaVenta;
using CommunityToolkit.Mvvm.Messaging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using ControlesUsuario.Dialogs;

namespace PlantillaVentaTests
{
    [TestClass]
    public class PlantillaVentaViewModelTests
    {
        //[TestMethod]
        //public void PlantillaVenta_CargarClientes_SiEsUnClienteDeEstado5NoPasaALosProductos()
        //{
        //    IAbridorPedidos abridorPedidos = A.Fake<IAbridorPedidos>();
        //    IServicioNavegacion regionManager = A.Fake<IServicioNavegacion>();
        //    IConfiguracion configuracion = A.Fake<IConfiguracion>();
        //    IPlantillaVentaService servicio = A.Fake<IPlantillaVentaService>();
        //    PlantillaVentaViewModel viewModel = new PlantillaVentaViewModel(abridorPedidos, regionManager, configuracion, servicio);
        //    ClienteJson cliente = new ClienteJson
        //    {
        //        estado = 5
        //    };
        //    A.CallTo(() => servicio.CargarClientesVendedor("busca", null, true)).Returns(new ObservableCollection<ClienteJson>
        //    {
        //        cliente
        //    });

        //    viewModel.filtroCliente = "busca";
        //    viewModel.cmdCargarClientesVendedor.Execute();
        //    viewModel.clienteSeleccionado = cliente;

        //    Assert.AreEqual("Selección del cliente", viewModel.CurrentWizardPage?.Title);
        //}

        [TestMethod]
        public void PlantillaVenta_BaseImponible_RedondeaLosDecimales()
        {
            IAbridorPedidos abridorPedidos = A.Fake<IAbridorPedidos>();
            IServicioNavegacion regionManager = A.Fake<IServicioNavegacion>();
            IConfiguracion configuracion = A.Fake<IConfiguracion>();
            IPlantillaVentaService servicio = A.Fake<IPlantillaVentaService>();
            IMessenger messenger = new WeakReferenceMessenger();
            IServicioDialogos dialogService = A.Fake<IServicioDialogos>();
            IPedidoVentaService pedidoVentaService = A.Fake<IPedidoVentaService>();
            IBorradorPlantillaVentaService servicioBorradores = A.Fake<IBorradorPlantillaVentaService>();
            A.CallTo(() => configuracion.LeerParametroSync(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.AlmacenRuta)).Returns("ALG");
            PlantillaVentaViewModel vm = new PlantillaVentaViewModel(abridorPedidos, regionManager, configuracion, servicio, messenger, dialogService, pedidoVentaService, servicioBorradores, A.Fake<IServicioAutenticacion>());
            vm.ListaFiltrableProductos.ListaOriginal = new ObservableCollection<IFiltrableItem>();
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta
            {
                cantidad = 1,
                precio = 4.5M,
                descuento = .35M
            });

            decimal baseImponible = vm.baseImponiblePedido;

            Assert.AreEqual(2.92M, baseImponible);
        }

        [TestMethod]
        public void PlantillaVenta_BaseImponiblePortes_RedondeaLosDecimales()
        {
            IAbridorPedidos abridorPedidos = A.Fake<IAbridorPedidos>();
            IServicioNavegacion regionManager = A.Fake<IServicioNavegacion>();
            IConfiguracion configuracion = A.Fake<IConfiguracion>();
            IPlantillaVentaService servicio = A.Fake<IPlantillaVentaService>();
            IMessenger messenger = new WeakReferenceMessenger();
            IServicioDialogos dialogService = A.Fake<IServicioDialogos>();
            IPedidoVentaService pedidoVentaService = A.Fake<IPedidoVentaService>();
            IBorradorPlantillaVentaService servicioBorradores = A.Fake<IBorradorPlantillaVentaService>();
            A.CallTo(() => configuracion.LeerParametroSync(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.AlmacenRuta)).Returns("ALG");
            PlantillaVentaViewModel vm = new PlantillaVentaViewModel(abridorPedidos, regionManager, configuracion, servicio, messenger, dialogService, pedidoVentaService, servicioBorradores, A.Fake<IServicioAutenticacion>());
            vm.ListaFiltrableProductos.ListaOriginal = new ObservableCollection<IFiltrableItem>();
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta
            {
                cantidad = 1,
                precio = 4.5M,
                descuento = .35M
            });

            decimal baseImponiblePortes = vm.baseImponibleParaPortes;

            Assert.AreEqual(2.92M, baseImponiblePortes);
        }

        #region Ganavisiones - FASE 6 Tests

        private (PlantillaVentaViewModel ViewModel, IServicioDialogos DialogService) CrearViewModelConMocks(
            HashSet<string> productosBonificablesIds = null)
        {
            IAbridorPedidos abridorPedidos = A.Fake<IAbridorPedidos>();
            IServicioNavegacion regionManager = A.Fake<IServicioNavegacion>();
            IConfiguracion configuracion = A.Fake<IConfiguracion>();
            IPlantillaVentaService servicioMock = A.Fake<IPlantillaVentaService>();
            IMessenger messenger = new WeakReferenceMessenger();
            IServicioDialogos dialogServiceMock = A.Fake<IServicioDialogos>();
            IPedidoVentaService pedidoVentaService = A.Fake<IPedidoVentaService>();
            IBorradorPlantillaVentaService servicioBorradores = A.Fake<IBorradorPlantillaVentaService>();

            A.CallTo(() => configuracion.LeerParametroSync(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.AlmacenRuta)).Returns("ALG");

            // Configurar evento para evitar null reference

            // Configurar productos bonificables
            if (productosBonificablesIds == null)
            {
                productosBonificablesIds = new HashSet<string>();
            }
            A.CallTo(() => servicioMock.CargarProductosBonificablesIds()).Returns(Task.FromResult(productosBonificablesIds));

            var vm = new PlantillaVentaViewModel(abridorPedidos, regionManager, configuracion, servicioMock, messenger, dialogServiceMock, pedidoVentaService, servicioBorradores, A.Fake<IServicioAutenticacion>());
            vm.ListaFiltrableProductos.ListaOriginal = new ObservableCollection<IFiltrableItem>();

            return (vm, dialogServiceMock);
        }

        // Helper para verificar que se pidió confirmación (antes: ShowDialog("ConfirmationDialog") de Prism,
        // que es lo que abren ShowConfirmation, ShowConfirmationAnswer y ShowConfirmationAsync)
        private static void VerifyConfirmationDialogCalled(IServicioDialogos dialogServiceMock, int times = 1)
        {
            var confirmaciones = A.CallTo(dialogServiceMock)
                .Where(call => call.Method.Name.StartsWith("ShowConfirmation")
                    || (call.Method.Name == nameof(IServicioDialogos.ShowDialog) && (string)call.Arguments[0] == "ConfirmationDialog")
                    || (call.Method.Name == nameof(IServicioDialogos.ShowDialogAsync) && (string)call.Arguments[0] == "ConfirmationDialog"));
            if (times == 0)
            {
                confirmaciones.MustNotHaveHappened();
            }
            else
            {
                confirmaciones.MustHaveHappened(times, Times.Exactly);
            }
        }

        [TestMethod]
        public async Task ActualizarProductosPedido_ProductoBonificable_PrimeraVez_NoMuestraDialogo_Issue314()
        {
            // Arrange
            var productosBonificables = new HashSet<string> { "PROD1" };
            var (vm, dialogServiceMock) = CrearViewModelConMocks(productosBonificables);

            // Simular la llegada (AlLlegar) para cargar el cache
            vm.AlLlegar(new ParametrosNavegacion());
            await Task.Delay(100); // Dar tiempo a que cargue el cache

            var linea = new LineaPlantillaVenta
            {
                producto = "PROD1",
                texto = "Producto de Prueba",
                cantidad = 1,
                fechaInsercion = DateTime.MaxValue // Primera vez en el pedido
            };
            vm.ListaFiltrableProductos.ListaOriginal.Add(linea);

            // Act
            vm.cmdActualizarProductosPedido.Execute(linea);

            // Assert - Issue #314: Ya no se muestra diálogo de confirmación para productos bonificables
            VerifyConfirmationDialogCalled(dialogServiceMock, 0);
        }

        [TestMethod]
        public async Task ActualizarProductosPedido_ProductoBonificable_NoEsPrimeraVez_NoMuestraDialogo()
        {
            // Arrange
            var productosBonificables = new HashSet<string> { "PROD1" };
            var (vm, dialogServiceMock) = CrearViewModelConMocks(productosBonificables);

            vm.AlLlegar(new ParametrosNavegacion());
            await Task.Delay(100);

            var linea = new LineaPlantillaVenta
            {
                producto = "PROD1",
                texto = "Producto de Prueba",
                cantidad = 2,
                fechaInsercion = DateTime.Now // Ya está en el pedido (no es primera vez)
            };
            vm.ListaFiltrableProductos.ListaOriginal.Add(linea);

            // Act
            vm.cmdActualizarProductosPedido.Execute(linea);

            // Assert - NO debe llamar al diálogo
            VerifyConfirmationDialogCalled(dialogServiceMock, 0);
        }

        [TestMethod]
        public async Task ActualizarProductosPedido_ProductoNoBonificable_PrimeraVez_NoMuestraDialogo()
        {
            // Arrange
            var productosBonificables = new HashSet<string> { "OTRO_PROD" };
            var (vm, dialogServiceMock) = CrearViewModelConMocks(productosBonificables);

            vm.AlLlegar(new ParametrosNavegacion());
            await Task.Delay(100);

            var linea = new LineaPlantillaVenta
            {
                producto = "PROD1", // No está en la lista de bonificables
                texto = "Producto Normal",
                cantidad = 1,
                fechaInsercion = DateTime.MaxValue
            };
            vm.ListaFiltrableProductos.ListaOriginal.Add(linea);

            // Act
            vm.cmdActualizarProductosPedido.Execute(linea);

            // Assert - NO debe llamar al diálogo
            VerifyConfirmationDialogCalled(dialogServiceMock, 0);
        }

        [TestMethod]
        public async Task ActualizarProductosPedido_ProductoBonificable_CantidadCero_NoMuestraDialogo()
        {
            // Arrange
            var productosBonificables = new HashSet<string> { "PROD1" };
            var (vm, dialogServiceMock) = CrearViewModelConMocks(productosBonificables);

            vm.AlLlegar(new ParametrosNavegacion());
            await Task.Delay(100);

            var linea = new LineaPlantillaVenta
            {
                producto = "PROD1",
                texto = "Producto de Prueba",
                cantidad = 0,
                cantidadOferta = 0, // Ambas cantidades en cero
                fechaInsercion = DateTime.MaxValue
            };
            vm.ListaFiltrableProductos.ListaOriginal.Add(linea);

            // Act
            vm.cmdActualizarProductosPedido.Execute(linea);

            // Assert - NO debe llamar al diálogo si no hay cantidad
            VerifyConfirmationDialogCalled(dialogServiceMock, 0);
        }

        [TestMethod]
        public async Task ActualizarProductosPedido_ProductoBonificable_ConCantidadOferta_NoMuestraDialogo_Issue314()
        {
            // Arrange
            var productosBonificables = new HashSet<string> { "PROD1" };
            var (vm, dialogServiceMock) = CrearViewModelConMocks(productosBonificables);

            vm.AlLlegar(new ParametrosNavegacion());
            await Task.Delay(100);

            var linea = new LineaPlantillaVenta
            {
                producto = "PROD1",
                texto = "Producto de Prueba",
                cantidad = 0,
                cantidadOferta = 1, // Solo cantidadOferta
                fechaInsercion = DateTime.MaxValue
            };
            vm.ListaFiltrableProductos.ListaOriginal.Add(linea);

            // Act
            vm.cmdActualizarProductosPedido.Execute(linea);

            // Assert - Issue #314: Ya no se muestra diálogo de confirmación para productos bonificables
            VerifyConfirmationDialogCalled(dialogServiceMock, 0);
        }

        [TestMethod]
        public async Task ActualizarProductosPedido_ProductoBonificable_NuncaRevierteCantidades_Issue314()
        {
            // Arrange
            var productosBonificables = new HashSet<string> { "PROD1" };
            var (vm, dialogServiceMock) = CrearViewModelConMocks(productosBonificables);

            vm.AlLlegar(new ParametrosNavegacion());
            await Task.Delay(100);

            var linea = new LineaPlantillaVenta
            {
                producto = "PROD1",
                texto = "Producto de Prueba",
                cantidad = 5,
                cantidadOferta = 2,
                fechaInsercion = DateTime.MaxValue
            };
            vm.ListaFiltrableProductos.ListaOriginal.Add(linea);

            // Act
            vm.cmdActualizarProductosPedido.Execute(linea);

            // Assert - Issue #314: Sin diálogo, las cantidades se mantienen siempre
            Assert.AreEqual(5, linea.cantidad, "La cantidad debería mantenerse sin diálogo");
            Assert.AreEqual(2, linea.cantidadOferta, "La cantidadOferta debería mantenerse sin diálogo");
            VerifyConfirmationDialogCalled(dialogServiceMock, 0);
        }

        [TestMethod]
        public async Task ActualizarProductosPedido_UsuarioAcepta_MantieneCantidades()
        {
            // Arrange
            var productosBonificables = new HashSet<string> { "PROD1" };
            var (vm, dialogServiceMock) = CrearViewModelConMocks(productosBonificables);

            // Configurar las confirmaciones para que simulen que el usuario acepta
            A.CallTo(() => dialogServiceMock.ShowConfirmation(A<string>.Ignored, A<string>.Ignored, A<Action<ResultadoDialogo>>.Ignored))
                .Invokes((string title, string message, Action<ResultadoDialogo> callback) => callback(new ResultadoDialogo(ResultadoBoton.OK)));
            A.CallTo(() => dialogServiceMock.ShowConfirmationAnswer(A<string>.Ignored, A<string>.Ignored)).Returns(true);
            A.CallTo(() => dialogServiceMock.ShowConfirmationAsync(A<string>.Ignored, A<string>.Ignored)).Returns(Task.FromResult(true));

            vm.AlLlegar(new ParametrosNavegacion());
            await Task.Delay(100);

            var linea = new LineaPlantillaVenta
            {
                producto = "PROD1",
                texto = "Producto de Prueba",
                cantidad = 5,
                cantidadOferta = 2,
                fechaInsercion = DateTime.MaxValue
            };
            vm.ListaFiltrableProductos.ListaOriginal.Add(linea);

            // Act
            vm.cmdActualizarProductosPedido.Execute(linea);

            // Assert - Las cantidades deben mantenerse
            Assert.AreEqual(5, linea.cantidad, "La cantidad debería mantenerse tras aceptar");
            Assert.AreEqual(2, linea.cantidadOferta, "La cantidadOferta debería mantenerse tras aceptar");
        }

        [TestMethod]
        public void ActualizarProductosPedido_CacheNoInicializado_NoMuestraDialogo()
        {
            // Arrange - Sin llamar a AlLlegar, el cache será null
            var productosBonificables = new HashSet<string> { "PROD1" };
            var (vm, dialogServiceMock) = CrearViewModelConMocks(productosBonificables);
            // NO llamamos a AlLlegar, así _productosBonificablesIds será null

            var linea = new LineaPlantillaVenta
            {
                producto = "PROD1",
                texto = "Producto de Prueba",
                cantidad = 1,
                fechaInsercion = DateTime.MaxValue
            };
            vm.ListaFiltrableProductos.ListaOriginal.Add(linea);

            // Act
            vm.cmdActualizarProductosPedido.Execute(linea);

            // Assert - NO debe llamar al diálogo si el cache es null
            VerifyConfirmationDialogCalled(dialogServiceMock, 0);
        }

        #endregion

        #region Estado Synchronization Tests - Issue #287

        [TestMethod]
        public void FormaVentaSeleccionada_AlCambiar_SincronizaConEstado()
        {
            // Arrange
            var (vm, _) = CrearViewModelConMocks();

            // Act
            vm.formaVentaSeleccionada = 2; // Teléfono

            // Assert
            Assert.AreEqual(2, vm.Estado.FormaVenta);
        }

        [TestMethod]
        public void EsPresupuesto_AlCambiar_SincronizaConEstado()
        {
            // Arrange
            var (vm, _) = CrearViewModelConMocks();

            // Act
            vm.EsPresupuesto = true;

            // Assert
            Assert.IsTrue(vm.Estado.EsPresupuesto);
        }

        [TestMethod]
        public void ComentarioRuta_AlCambiar_SincronizaConEstado()
        {
            // Arrange
            var (vm, _) = CrearViewModelConMocks();

            // Act
            vm.ComentarioRuta = "Test comentario";

            // Assert
            Assert.AreEqual("Test comentario", vm.Estado.ComentarioRuta);
        }

        [TestMethod]
        public void FechaEntrega_AlCambiar_SincronizaConEstado()
        {
            // Arrange
            var (vm, _) = CrearViewModelConMocks();
            var fechaEsperada = new DateTime(2025, 6, 15);

            // Act
            vm.fechaEntrega = fechaEsperada;

            // Assert
            Assert.AreEqual(fechaEsperada, vm.Estado.FechaEntrega);
        }

        [TestMethod]
        public void CobroTarjetaCorreo_AlCambiar_SincronizaConEstado()
        {
            // Arrange
            var (vm, _) = CrearViewModelConMocks();

            // Act
            vm.CobroTarjetaCorreo = "test@example.com";

            // Assert
            Assert.AreEqual("test@example.com", vm.Estado.CobroTarjetaCorreo);
        }

        [TestMethod]
        public void CobroTarjetaMovil_AlCambiar_SincronizaConEstado()
        {
            // Arrange
            var (vm, _) = CrearViewModelConMocks();

            // Act
            vm.CobroTarjetaMovil = "612345678";

            // Assert
            Assert.AreEqual("612345678", vm.Estado.CobroTarjetaMovil);
        }

        // Sugerencia 1554: mismo núcleo que el detalle del pedido; solo se rellena lo vacío (ni lo tecleado ni lo del borrador).
        private static PlantillaVentaViewModel VmConFicha(string telefono, string correo, bool facturaElectronica)
        {
            IPlantillaVentaService servicio = A.Fake<IPlantillaVentaService>();
            IConfiguracion configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.LeerParametroSync(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.AlmacenRuta)).Returns("ALG");
            A.CallTo(() => servicio.CargarProductosBonificablesIds()).Returns(Task.FromResult(new HashSet<string>()));
            A.CallTo(() => servicio.CargarCliente("1", "15191", "0")).Returns(Task.FromResult(new Nesto.Modulos.Cliente.ClienteCrear
            {
                PersonasContacto = new List<Nesto.Modulos.Cliente.PersonaContactoDTO>
                {
                    new Nesto.Modulos.Cliente.PersonaContactoDTO { CorreoElectronico = "tienda@cliente.es" },
                    new Nesto.Modulos.Cliente.PersonaContactoDTO { CorreoElectronico = correo, FacturacionElectronica = facturaElectronica }
                }
            }));
            var vm = new PlantillaVentaViewModel(A.Fake<IAbridorPedidos>(), A.Fake<IServicioNavegacion>(), configuracion, servicio, new WeakReferenceMessenger(),
                A.Fake<IServicioDialogos>(), A.Fake<IPedidoVentaService>(), A.Fake<IBorradorPlantillaVentaService>(), A.Fake<IServicioAutenticacion>());
            vm._clienteSeleccionado = new ClienteJson { empresa = "1", cliente = "15191", contacto = "0", telefono = telefono };
            return vm;
        }

        [TestMethod]
        public async Task RellenarCorreoYMovilTarjeta_CamposVacios_ConLaFicha()
        {
            var vm = VmConFicha("916281914 / 612 34 56 78", "facturas@cliente.es", facturaElectronica: true);

            await vm.RellenarCorreoYMovilTarjetaAsync();

            Assert.AreEqual("facturas@cliente.es", vm.CobroTarjetaCorreo);
            Assert.AreEqual("612345678", vm.CobroTarjetaMovil);
        }

        [TestMethod]
        public async Task RellenarCorreoYMovilTarjeta_SinFacturaElectronica_ElPrimeroConCorreo()
        {
            var vm = VmConFicha("612345678", "otra@cliente.es", facturaElectronica: false);

            await vm.RellenarCorreoYMovilTarjetaAsync();

            Assert.AreEqual("tienda@cliente.es", vm.CobroTarjetaCorreo);
        }

        [TestMethod]
        public async Task RellenarCorreoYMovilTarjeta_LoQueYaHay_NoSePisa()
        {
            var vm = VmConFicha("612345678", "facturas@cliente.es", facturaElectronica: true);
            vm.CobroTarjetaCorreo = "del.borrador@cliente.es";

            await vm.RellenarCorreoYMovilTarjetaAsync();

            Assert.AreEqual("del.borrador@cliente.es", vm.CobroTarjetaCorreo);
            Assert.AreEqual("612345678", vm.CobroTarjetaMovil);
        }

        #endregion

        #region Borrador FechaEntrega Tests

        [TestMethod]
        public void FechaEntrega_RestaurarBorradorConFechaAnteriorAMinima_AjustaAlMinimo()
        {
            // Arrange
            var (vm, _) = CrearViewModelConMocks();
            var fechaMinima = DateTime.Today;
            var fechaBorrador = DateTime.Today.AddDays(-2); // Borrador guardado hace 2 días

            // Simulate: fechaMinimaEntrega se calcula durante la carga del cliente
            vm.fechaMinimaEntrega = fechaMinima;

            // Act: restaurar fecha del borrador que está en el pasado
            vm.fechaEntrega = fechaBorrador;

            // Assert: fechaEntrega no debe ser anterior a fechaMinimaEntrega
            // (el DateTimePicker de WPF lanza ArgumentOutOfRangeException si Value < Minimum)
            Assert.IsTrue(vm.fechaEntrega >= vm.fechaMinimaEntrega,
                $"fechaEntrega ({vm.fechaEntrega:d}) no debería ser anterior a fechaMinimaEntrega ({vm.fechaMinimaEntrega:d})");
        }

        #endregion

        #region ComentarioPicking al cambiar contacto - Issue #297

        [TestMethod]
        public void DireccionEntrega_CambiarContacto_SinModificacionUsuario_ActualizaSilenciosamente()
        {
            // Arrange
            var (vm, dialogServiceMock) = CrearViewModelConMocks();
            vm.Estado.ComentarioPickingCliente = "Dejar en recepción";
            vm.Estado.ComentarioPicking = "Dejar en recepción"; // No modificado

            var nuevaDireccion = new ControlesUsuario.Models.DireccionesEntregaCliente
            {
                contacto = "1",
                comentarioPicking = "Portería lateral",
                codigoPostal = "28001",
                plazosPago = "CAMBIO"
            };

            // Act
            vm.direccionEntregaSeleccionada = nuevaDireccion;

            // Assert - Actualización silenciosa sin diálogo
            Assert.AreEqual("Portería lateral", vm.Estado.ComentarioPicking);
            Assert.AreEqual("Portería lateral", vm.Estado.ComentarioPickingCliente);
            VerifyConfirmationDialogCalled(dialogServiceMock, 0);
        }

        // Nesto#362: tras eliminar el diálogo del setter, si el usuario tiene
        // un comentario personalizado se respeta y solo se actualiza el
        // comentario por defecto (ComentarioPickingCliente). Sustituye al test
        // antiguo de #297 que validaba el diálogo (eliminado por causar spam).
        [TestMethod]
        public void DireccionEntrega_CambiarContacto_ConModificacionUsuario_RespetaComentarioUsuarioSinDialogo()
        {
            // Arrange
            var (vm, dialogServiceMock) = CrearViewModelConMocks();
            vm.Estado.ComentarioPickingCliente = "Dejar en recepción";
            vm.Estado.ComentarioPicking = "Dejar en recepción - PREGUNTAR POR MARÍA"; // Modificado

            var nuevaDireccion = new ControlesUsuario.Models.DireccionesEntregaCliente
            {
                contacto = "1",
                comentarioPicking = "Portería lateral",
                codigoPostal = "28001",
                plazosPago = "CAMBIO"
            };

            // Act
            vm.direccionEntregaSeleccionada = nuevaDireccion;

            // Assert: sin diálogo, comentario del usuario intacto y default actualizado.
            VerifyConfirmationDialogCalled(dialogServiceMock, 0);
            Assert.AreEqual("Dejar en recepción - PREGUNTAR POR MARÍA", vm.Estado.ComentarioPicking);
            Assert.AreEqual("Portería lateral", vm.Estado.ComentarioPickingCliente);
        }

        // Regresión Nesto#362: el setter de direccionEntregaSeleccionada se invoca
        // varias veces al añadir líneas en la pantalla de productos, y cada
        // reasignación disparaba el diálogo "Comentario de picking personalizado"
        // si el usuario había modificado el comentario. El aviso se repetía línea
        // por línea, dejando inoperativa la plantilla. La protección correcta es
        // que el setter NUNCA muestre el diálogo: si el usuario tiene un
        // comentario propio, se respeta tal cual y solo se actualiza
        // ComentarioPickingCliente (el por defecto del nuevo contacto).
        [TestMethod]
        public void DireccionEntrega_ReasignacionConComentarioModificado_NoMuestraDialogo()
        {
            // Arrange
            var (vm, dialogServiceMock) = CrearViewModelConMocks();
            vm.Estado.ComentarioPickingCliente = "Dejar en recepción";
            vm.Estado.ComentarioPicking = "Dejar en recepción - PREGUNTAR POR MARÍA";

            var nuevaDireccion = new ControlesUsuario.Models.DireccionesEntregaCliente
            {
                contacto = "1",
                comentarioPicking = "Portería lateral",
                codigoPostal = "28001",
                plazosPago = "CAMBIO"
            };

            // Act: asignar varias veces (simula lo que pasa al añadir líneas
            // sucesivas en la pantalla de productos).
            vm.direccionEntregaSeleccionada = nuevaDireccion;
            vm.direccionEntregaSeleccionada = nuevaDireccion;
            vm.direccionEntregaSeleccionada = nuevaDireccion;

            // Assert: ningún diálogo se ha mostrado, ni la primera vez ni las
            // siguientes. Y el comentario del usuario se respeta.
            VerifyConfirmationDialogCalled(dialogServiceMock, 0);
            Assert.AreEqual("Dejar en recepción - PREGUNTAR POR MARÍA", vm.Estado.ComentarioPicking,
                "El comentario personalizado del usuario debe respetarse, no pisarse al cambiar de contacto.");
            Assert.AreEqual("Portería lateral", vm.Estado.ComentarioPickingCliente,
                "ComentarioPickingCliente (el por defecto del contacto) sí debe actualizarse silenciosamente.");
        }

        [TestMethod]
        public void DireccionEntrega_CambiarContacto_AmbosNulos_NoMuestraDialogo()
        {
            // Arrange
            var (vm, dialogServiceMock) = CrearViewModelConMocks();
            vm.Estado.ComentarioPickingCliente = null;
            vm.Estado.ComentarioPicking = null;

            var nuevaDireccion = new ControlesUsuario.Models.DireccionesEntregaCliente
            {
                contacto = "1",
                comentarioPicking = "Nuevo comentario",
                codigoPostal = "28001",
                plazosPago = "CAMBIO"
            };

            // Act
            vm.direccionEntregaSeleccionada = nuevaDireccion;

            // Assert
            Assert.AreEqual("Nuevo comentario", vm.Estado.ComentarioPicking);
            Assert.AreEqual("Nuevo comentario", vm.Estado.ComentarioPickingCliente);
            VerifyConfirmationDialogCalled(dialogServiceMock, 0);
        }

        #endregion

        #region Etiquetas Portes - Bug orden de actualización

        private PlantillaVentaViewModel CrearViewModelConPortes(
            decimal importePortes = 7M,
            decimal importeMinimoPedidoSinPortes = 100M,
            decimal comisionReembolso = 0M,
            bool esContraReembolso = false)
        {
            var (vm, _) = CrearViewModelConMocks();
            vm._clienteSeleccionado = new ClienteJson
            {
                empresa = "1",
                cliente = "00000",
                contacto = "0",
                iva = "G21",
                cifNif = "12345678A"
            };
            vm._resultadoPortes = new ResultadoPortesDTO
            {
                ImportePortes = importePortes,
                ImporteMinimoPedidoSinPortes = importeMinimoPedidoSinPortes,
                ComisionReembolso = comisionReembolso,
                EsContraReembolso = esContraReembolso
            };
            return vm;
        }

        [TestMethod]
        public void Portes_SinProductos_TotalPedidoConPortesEsCero()
        {
            // Arrange: cliente fuera de Madrid, sin productos
            var vm = CrearViewModelConPortes();

            // Act
            var total = vm.totalPedidoConPortes;

            // Assert: sin productos, el total debe ser 0
            Assert.AreEqual(0M, total,
                "Sin productos, totalPedidoConPortes debe ser 0 (no 8,47€)");
        }

        [TestMethod]
        public void Portes_SinProductos_ImportePortesMostrarEsCero()
        {
            // Arrange: sin productos
            var vm = CrearViewModelConPortes();

            // Act
            var portes = vm.ImportePortesMostrar;

            // Assert
            Assert.AreEqual(0M, portes,
                "Sin productos, ImportePortesMostrar debe ser 0");
        }

        [TestMethod]
        public void Portes_SinProductos_BaseImponiblePedidoConPortesEsCero()
        {
            // Arrange: sin productos
            var vm = CrearViewModelConPortes();

            // Act
            var baseConPortes = vm.baseImponiblePedidoConPortes;

            // Assert
            Assert.AreEqual(0M, baseConPortes,
                "Sin productos, baseImponiblePedidoConPortes debe ser 0");
        }

        [TestMethod]
        public void Portes_SinProductos_BaseImponibleParaPortesEsCero()
        {
            // Arrange: sin productos
            var vm = CrearViewModelConPortes();

            // Act
            var baseParaPortes = vm.baseImponibleParaPortes;

            // Assert
            Assert.AreEqual(0M, baseParaPortes,
                "Sin productos, baseImponibleParaPortes debe ser 0");
        }

        [TestMethod]
        public void Portes_SinProductos_TextoPortesFaltan100()
        {
            // Arrange: sin productos, umbral 100€
            var vm = CrearViewModelConPortes();

            // Act
            var texto = vm.TextoPortes;

            // Assert
            Assert.IsTrue(texto.Contains("100"),
                $"Sin productos, debería faltar 100€ para portes. TextoPortes: '{texto}'");
        }

        [TestMethod]
        public void Portes_ConProductos_BaseImponiblePedidoAplicaDescuento()
        {
            // Arrange: 24 uds x 4,95€ con 50% descuento
            var vm = CrearViewModelConPortes();
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta
            {
                cantidad = 24,
                precio = 4.95M,
                descuento = 0.5M
            });

            // Act
            var baseImponible = vm.baseImponiblePedido;

            // Assert: 24 * 4.95 = 118.80 bruto, - 59.40 dto = 59.40
            Assert.AreEqual(59.40M, baseImponible,
                "baseImponiblePedido debe aplicar el descuento (59,40€, no 118,80€)");
        }

        [TestMethod]
        public void Portes_ConProductos_BaseImponibleParaPortesCorrecta()
        {
            // Arrange: 24 uds x 4,95€ con 50% descuento
            var vm = CrearViewModelConPortes();
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta
            {
                cantidad = 24,
                precio = 4.95M,
                descuento = 0.5M
            });

            // Act
            var baseParaPortes = vm.baseImponibleParaPortes;

            // Assert
            Assert.AreEqual(59.40M, baseParaPortes,
                "baseImponibleParaPortes debe ser 59,40€");
        }

        [TestMethod]
        public void Portes_ConProductos_ImportePortesMostrarDevuelveSieteEuros()
        {
            // Arrange: base 59.40 < umbral 100, hay que cobrar portes
            var vm = CrearViewModelConPortes();
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta
            {
                cantidad = 24,
                precio = 4.95M,
                descuento = 0.5M
            });

            // Act
            var portes = vm.ImportePortesMostrar;

            // Assert
            Assert.AreEqual(7M, portes,
                "Con base 59,40€ < umbral 100€, ImportePortesMostrar debe ser 7€");
        }

        [TestMethod]
        public void Portes_ConProductos_BaseImponiblePedidoConPortesIncluyePortes()
        {
            // Arrange
            var vm = CrearViewModelConPortes();
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta
            {
                cantidad = 24,
                precio = 4.95M,
                descuento = 0.5M
            });

            // Act
            var baseConPortes = vm.baseImponiblePedidoConPortes;

            // Assert: 59.40 + 7 = 66.40
            Assert.AreEqual(66.40M, baseConPortes,
                "baseImponiblePedidoConPortes debe ser 66,40€ (59,40 + 7 portes), no 118,80€");
        }

        [TestMethod]
        public void Portes_ConProductos_TotalPedidoConPortesIncluyeIVA()
        {
            // Arrange: 24 x 4.95 con 50% dto, cliente con IVA 21%
            var vm = CrearViewModelConPortes();
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta
            {
                cantidad = 24,
                precio = 4.95M,
                descuento = 0.5M
            });

            // Act
            var total = vm.totalPedidoConPortes;

            // Assert: (59.40 + 7) * 1.21 = 66.40 * 1.21 = 80.344
            // totalPedido = 59.40 * 1.21 = 71.874, portesConIva = 7 * 1.21 = 8.47
            // total = 71.874 + 8.47 = 80.344
            Assert.AreEqual(80.344M, total,
                "totalPedidoConPortes debe ser 80,344€ (base 59,40 + portes 7, todo con IVA 21%)");
        }

        [TestMethod]
        public void Portes_ConProductos_TextoPortesFaltanParaPagados()
        {
            // Arrange: base 59.40 < umbral 100
            var vm = CrearViewModelConPortes();
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta
            {
                cantidad = 24,
                precio = 4.95M,
                descuento = 0.5M
            });

            // Act
            var texto = vm.TextoPortes;

            // Assert: falta 100 - 59.40 = 40.60
            Assert.IsFalse(texto.Contains("pagados") && !texto.Contains("Faltan"),
                $"Con base 59,40€ < umbral 100€, no debería decir 'Pedido con portes pagados'. TextoPortes: '{texto}'");
            Assert.IsTrue(texto.Contains("40,60") || texto.Contains("40.60"),
                $"Debería indicar que faltan 40,60€. TextoPortes: '{texto}'");
        }

        [TestMethod]
        public void Portes_ConProductos_PortesGratisEsFalse()
        {
            // Arrange: base 59.40 < umbral 100
            var vm = CrearViewModelConPortes();
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta
            {
                cantidad = 24,
                precio = 4.95M,
                descuento = 0.5M
            });

            // Act & Assert
            Assert.IsFalse(vm.PortesGratis,
                "Con base 59,40€ < umbral 100€, PortesGratis debe ser false");
        }

        [TestMethod]
        public void Portes_SinProductos_ListaConPortesEsNull()
        {
            // Arrange: sin productos
            var vm = CrearViewModelConPortes();

            // Act
            var lista = vm.listaProductosPedidoConPortes;

            // Assert: sin productos, la lista está vacía (no hay línea de portes)
            Assert.IsTrue(lista == null || lista.Count == 0,
                "Sin productos no debe haber línea de portes");
        }

        [TestMethod]
        public void Portes_ConProductos_ListaConPortesIncluyeLineaPortes()
        {
            // Arrange: base 59.40 < umbral 100, hay que cobrar portes
            var vm = CrearViewModelConPortes();
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta
            {
                cantidad = 24,
                precio = 4.95M,
                descuento = 0.5M
            });

            // Act
            var lista = vm.listaProductosPedidoConPortes;

            // Assert: debe incluir el producto + la línea de portes simulada
            Assert.AreEqual(2, lista.Count, "Debe haber 1 producto + 1 línea de portes");
            var lineaPortes = lista.Last();
            Assert.IsTrue(lineaPortes.esLineaPortes, "La última línea debe ser la de portes");
            Assert.AreEqual("Portes", lineaPortes.texto);
            Assert.AreEqual(7M, lineaPortes.precio);
            Assert.AreEqual(1, lineaPortes.cantidad);
        }

        [TestMethod]
        public void Portes_ConProductos_PortesPagados_ListaSinLineaPortes()
        {
            // Arrange: base > umbral, portes gratis
            var vm = CrearViewModelConPortes(importePortes: 7M, importeMinimoPedidoSinPortes: 50M);
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta
            {
                cantidad = 24,
                precio = 4.95M,
                descuento = 0.5M
            });

            // Act
            var lista = vm.listaProductosPedidoConPortes;

            // Assert: base 59.40 >= umbral 50, portes gratis, no debe haber línea de portes
            Assert.AreEqual(1, lista.Count, "Solo debe haber 1 producto, sin línea de portes");
            Assert.IsFalse(lista[0].esLineaPortes);
        }

        [TestMethod]
        public void Portes_PropiedadesIdempotentes_MismoResultadoEnMultiplesLecturas()
        {
            // Arrange
            var vm = CrearViewModelConPortes();
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta
            {
                cantidad = 24,
                precio = 4.95M,
                descuento = 0.5M
            });

            // Act: leer en distintos órdenes
            var total1 = vm.totalPedidoConPortes;
            var base1 = vm.baseImponiblePedido;
            var basePortes1 = vm.baseImponiblePedidoConPortes;
            var portes1 = vm.ImportePortesMostrar;

            // Segunda lectura en orden inverso
            var portes2 = vm.ImportePortesMostrar;
            var basePortes2 = vm.baseImponiblePedidoConPortes;
            var base2 = vm.baseImponiblePedido;
            var total2 = vm.totalPedidoConPortes;

            // Assert: las lecturas deben ser idempotentes
            Assert.AreEqual(total1, total2, "totalPedidoConPortes no es idempotente");
            Assert.AreEqual(base1, base2, "baseImponiblePedido no es idempotente");
            Assert.AreEqual(basePortes1, basePortes2, "baseImponiblePedidoConPortes no es idempotente");
            Assert.AreEqual(portes1, portes2, "ImportePortesMostrar no es idempotente");
        }

        [TestMethod]
        public void Portes_ProductoEstado4_ConServirJunto_StockGlobalSuficiente_CuentaParaPortes()
        {
            // Bug: producto estado 4, 2 uds pedidas, stock almacén 1, stock global 4
            // Con servirJunto=true, la línea debe contar para baseImponibleParaPortes
            var vm = CrearViewModelConPortes();
            vm._direccionEntregaSeleccionada = new DireccionesEntregaCliente { servirJunto = true };
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta
            {
                estado = 0, cantidad = 1, precio = 80.96M, descuento = 0,
                stockActualizado = true, cantidadDisponible = 10, StockDisponibleTodosLosAlmacenes = 10
            });
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta
            {
                estado = 4, cantidad = 2, precio = 38M, descuento = 0,
                stockActualizado = true, cantidadDisponible = 1, StockDisponibleTodosLosAlmacenes = 4
            });

            var baseParaPortes = vm.baseImponibleParaPortes;

            // 80.96 + (2 * 38) = 156.96 — ambas líneas deben contar
            Assert.AreEqual(156.96M, baseParaPortes,
                "Con servirJunto y stock global suficiente, la línea de estado 4 debe contar para portes");
        }

        [TestMethod]
        public void Portes_Modo4_AhoraLoQueHayYElRestoDeUnaVez_CuentaComoEntregaUnica()
        {
            // NestoAPI#482: para portes, el modo 4 es entrega única como el 1 (misma regla que la API).
            var vm = CrearViewModelConPortes();
            vm.direccionEntregaSeleccionada = new DireccionesEntregaCliente { servirJunto = false };
            vm.ModoServicio = Nesto.Models.ModosServicio.AHORA_LO_QUE_HAY_Y_EL_RESTO_DE_UNA_VEZ;
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta
            {
                estado = 4, cantidad = 2, precio = 38M, descuento = 0,
                stockActualizado = true, cantidadDisponible = 1, StockDisponibleTodosLosAlmacenes = 4
            });

            Assert.AreEqual(76M, vm.baseImponibleParaPortes, "En modo 4 la línea sin stock en el almacén también cuenta");

            vm.ModoServicio = Nesto.Models.ModosServicio.TRAS_REPONER_DE_TIENDAS;
            Assert.AreEqual(0M, vm.baseImponibleParaPortes, "En modo 3 es por entrega: la línea sobre pedido no cuenta");
        }

        [TestMethod]
        public void Portes_ProductoEstado4_SinServirJunto_StockAlmacenInsuficiente_NoCuentaParaPortes()
        {
            // Sin servirJunto, stock almacén insuficiente → la línea NO cuenta para portes
            var vm = CrearViewModelConPortes();
            vm._direccionEntregaSeleccionada = new DireccionesEntregaCliente { servirJunto = false };
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta
            {
                estado = 0, cantidad = 1, precio = 80.96M, descuento = 0,
                stockActualizado = true, cantidadDisponible = 10, StockDisponibleTodosLosAlmacenes = 10
            });
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta
            {
                estado = 4, cantidad = 2, precio = 38M, descuento = 0,
                stockActualizado = true, cantidadDisponible = 1, StockDisponibleTodosLosAlmacenes = 4
            });

            var baseParaPortes = vm.baseImponibleParaPortes;

            // Solo 80.96 — la línea de estado 4 no cuenta porque sin servirJunto
            // solo se mira stock del almacén (1 < 2)
            Assert.AreEqual(80.96M, baseParaPortes,
                "Sin servirJunto y stock almacén insuficiente, la línea de estado 4 NO debe contar para portes");
        }

        [TestMethod]
        public void Portes_DireccionNull_MandaElModoPorDefecto()
        {
            // NestoAPI#482 (16/09/26): sin dirección seleccionada (carga inicial) el pedido nacerá en el
            // modo por defecto. Antes se asumía servirJunto=true; ahora el por defecto es «tras reponer
            // de tiendas» (por entrega) salvo que el parámetro del usuario diga otra cosa.
            var vm = CrearViewModelConPortes();
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta
            {
                estado = 4, cantidad = 2, precio = 38M, descuento = 0,
                stockActualizado = true, cantidadDisponible = 1, StockDisponibleTodosLosAlmacenes = 4
            });

            Assert.AreEqual(0M, vm.baseImponibleParaPortes, "Modo 3 por defecto: la línea sin stock en el almacén no cuenta");

            vm.ModoServicioPorDefecto = Nesto.Models.ModosServicio.TODO_JUNTO;
            Assert.AreEqual(76M, vm.baseImponibleParaPortes, "Con el parámetro en «Todo junto», cuenta el stock global");
        }

        #endregion

        #region Issue #159 - Línea virtual de comisión contra reembolso

        [TestMethod]
        public void Reembolso_ConProductosYContraReembolso_ListaIncluyeLineaReembolso()
        {
            // Arrange: contra reembolso con comisión 3€
            var vm = CrearViewModelConPortes(
                importePortes: 7M,
                importeMinimoPedidoSinPortes: 50M,
                comisionReembolso: 3M,
                esContraReembolso: true);
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta
            {
                cantidad = 24,
                precio = 4.95M,
                descuento = 0.5M
            });

            // Act
            var lista = vm.listaProductosPedidoConPortes;

            // Assert: producto + portes + reembolso. Base=59.40 < umbral 50? no, es >= 50
            // Con umbral 50 base >= umbral → portes gratis, pero reembolso sí.
            var lineaReembolso = lista.FirstOrDefault(l => l.esLineaReembolso);
            Assert.IsNotNull(lineaReembolso, "Debe existir la línea de comisión reembolso");
            Assert.AreEqual("Comisión contra reembolso", lineaReembolso.texto);
            Assert.AreEqual(3M, lineaReembolso.precio);
            Assert.AreEqual(1, lineaReembolso.cantidad);
        }

        [TestMethod]
        public void Reembolso_NoEsContraReembolso_ListaSinLineaReembolso()
        {
            var vm = CrearViewModelConPortes(
                comisionReembolso: 3M,
                esContraReembolso: false);
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta
            {
                cantidad = 1, precio = 100M
            });

            var lista = vm.listaProductosPedidoConPortes;

            Assert.IsFalse(lista.Any(l => l.esLineaReembolso),
                "Si no es contra reembolso no debe haber línea de comisión");
        }

        [TestMethod]
        public void Reembolso_SinProductos_ListaSinLineaReembolso()
        {
            // Sin productos la línea de reembolso no debe añadirse.
            var vm = CrearViewModelConPortes(
                comisionReembolso: 3M,
                esContraReembolso: true);

            var lista = vm.listaProductosPedidoConPortes;

            Assert.IsTrue(lista == null || !lista.Any(l => l.esLineaReembolso),
                "Sin productos no debe añadirse línea de reembolso");
        }

        [TestMethod]
        public void Reembolso_ComisionCero_ListaSinLineaReembolso()
        {
            // Aunque sea contra reembolso, si la comisión es 0 no añadimos línea.
            var vm = CrearViewModelConPortes(
                comisionReembolso: 0M,
                esContraReembolso: true);
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta
            {
                cantidad = 1, precio = 100M
            });

            var lista = vm.listaProductosPedidoConPortes;

            Assert.IsFalse(lista.Any(l => l.esLineaReembolso));
        }

        [TestMethod]
        public void Reembolso_BaseImponibleConPortes_IncluyeElImporteDeReembolso()
        {
            var vm = CrearViewModelConPortes(
                importePortes: 7M,
                importeMinimoPedidoSinPortes: 1M, // portes siempre gratis con este umbral
                comisionReembolso: 3M,
                esContraReembolso: true);
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta
            {
                cantidad = 1, precio = 100M
            });

            // Base productos 100 + reembolso 3 = 103 (portes gratis con umbral 1)
            Assert.AreEqual(103M, vm.baseImponiblePedidoConPortes);
        }

        #endregion

        #region "Issue #366: aviso de fechas distintas al unir pedido"

        [TestMethod]
        public void DetectarConflictoFechasUnion_FechasCoinciden_NoHayConflicto()
        {
            var fecha = new DateTime(2026, 5, 29);

            var resultado = PlantillaVentaViewModel.DetectarConflictoFechasUnion(
                123456, new[] { fecha }, new[] { fecha });

            Assert.IsFalse(resultado.HayConflicto);
        }

        [TestMethod]
        public void DetectarConflictoFechasUnion_AmpliacionConFechaDistinta_HayConflictoYAlineaAExistente()
        {
            var fechaExistente = new DateTime(2026, 5, 29);
            var fechaAmpliacion = new DateTime(2026, 5, 30);

            var resultado = PlantillaVentaViewModel.DetectarConflictoFechasUnion(
                123456, new[] { fechaExistente }, new[] { fechaAmpliacion });

            Assert.IsTrue(resultado.HayConflicto);
            Assert.AreEqual(fechaExistente, resultado.FechaDestino);
            StringAssert.Contains(resultado.Mensaje, "123456");
            StringAssert.Contains(resultado.Mensaje, fechaAmpliacion.ToString("d"));
            StringAssert.Contains(resultado.Mensaje, fechaExistente.ToString("d"));
        }

        [TestMethod]
        public void DetectarConflictoFechasUnion_PedidoExistenteSinFechas_NoHayConflicto()
        {
            var resultado = PlantillaVentaViewModel.DetectarConflictoFechasUnion(
                123456, new DateTime[0], new[] { new DateTime(2026, 5, 30) });

            Assert.IsFalse(resultado.HayConflicto);
        }

        [TestMethod]
        public void DetectarConflictoFechasUnion_ExistenteConVariasFechas_AlineaAlaMasTemprana()
        {
            var temprana = new DateTime(2026, 5, 29);
            var tardia = new DateTime(2026, 5, 30);

            var resultado = PlantillaVentaViewModel.DetectarConflictoFechasUnion(
                777, new[] { tardia, temprana }, new[] { new DateTime(2026, 6, 1) });

            Assert.IsTrue(resultado.HayConflicto);
            Assert.AreEqual(temprana, resultado.FechaDestino);
        }

        [TestMethod]
        public void DetectarConflictoFechasUnion_CoincidenciaParcial_HayConflicto()
        {
            var fechaComun = new DateTime(2026, 5, 29);
            var fechaExtra = new DateTime(2026, 5, 30);

            var resultado = PlantillaVentaViewModel.DetectarConflictoFechasUnion(
                999, new[] { fechaComun }, new[] { fechaComun, fechaExtra });

            Assert.IsTrue(resultado.HayConflicto);
            Assert.AreEqual(fechaComun, resultado.FechaDestino);
            StringAssert.Contains(resultado.Mensaje, fechaExtra.ToString("d"));
        }

        #endregion
    }
}

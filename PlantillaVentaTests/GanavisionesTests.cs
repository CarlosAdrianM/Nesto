using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Events;
using Nesto.Infrastructure.Services.ServirJunto;
using Nesto.Infrastructure.Shared;
using Nesto.Modulos.PedidoVenta;
using Nesto.Modulos.PlantillaVenta;
using CommunityToolkit.Mvvm.Messaging;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using ControlesUsuario.Dialogs;

namespace PlantillaVentaTests
{
    /// <summary>
    /// Tests para el sistema de Ganavisiones - FASES 7 y 8
    /// Issue #94
    /// </summary>
    [TestClass]
    public class GanavisionesTests
    {
        private PlantillaVentaViewModel CrearViewModel(bool conProductosBonificables = true)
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


            var vm = new PlantillaVentaViewModel(abridorPedidos, regionManager, configuracion, servicio, messenger, dialogService, pedidoVentaService, servicioBorradores, A.Fake<IServicioAutenticacion>());
            vm.ListaFiltrableProductos.ListaOriginal = new ObservableCollection<IFiltrableItem>();

            // Configurar productos bonificables usando reflexión (campo privado _productosBonificablesIds)
            if (conProductosBonificables)
            {
                var productosBonificablesIds = new HashSet<string> { "PROD_BONIFICABLE_1", "PROD_BONIFICABLE_2" };
                var field = typeof(PlantillaVentaViewModel).GetField("_productosBonificablesIds",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                field?.SetValue(vm, productosBonificablesIds);
            }

            return vm;
        }

        #region BaseImponibleBonificable Tests

        [TestMethod]
        public void BaseImponibleBonificable_SoloSumaProductosCOS()
        {
            // Arrange
            var vm = CrearViewModel();
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta
            {
                grupo = "COS",
                cantidad = 1,
                precio = 100M,
                descuento = 0M
            });

            // Act
            decimal baseImponible = vm.BaseImponibleBonificable;

            // Assert
            Assert.AreEqual(100M, baseImponible);
        }

        [TestMethod]
        public void BaseImponibleBonificable_SoloSumaProductosACC()
        {
            // Arrange
            var vm = CrearViewModel();
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta
            {
                grupo = "ACC",
                cantidad = 2,
                precio = 50M,
                descuento = 0M
            });

            // Act
            decimal baseImponible = vm.BaseImponibleBonificable;

            // Assert
            Assert.AreEqual(100M, baseImponible);
        }

        [TestMethod]
        public void ActualizarGruposBonificables_LaListaDelServidorManda_YConNullOVaciaSeConservaLaReserva()
        {
            // NestoAPI#466: la lista se lee de GET Ganavisiones/GruposBonificables; sin ella, reserva.
            var vm = CrearViewModel();
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta { grupo = "PEL", cantidad = 1, precio = 100M, descuento = 0M });
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta { grupo = "ACC", cantidad = 1, precio = 10M, descuento = 0M });
            try
            {
                PlantillaVentaViewModel.ActualizarGruposBonificables(new[] { " cos ", "PEL" });
                Assert.AreEqual(100M, vm.BaseImponibleBonificable, "el servidor manda: PEL cuenta y ACC no");

                PlantillaVentaViewModel.ActualizarGruposBonificables(null);
                PlantillaVentaViewModel.ActualizarGruposBonificables(new string[0]);
                PlantillaVentaViewModel.ActualizarGruposBonificables(new[] { "", "  " });
                Assert.AreEqual(100M, vm.BaseImponibleBonificable, "null o vacia no borran la lista que habia");
            }
            finally
            {
                PlantillaVentaViewModel.ActualizarGruposBonificables(PlantillaVentaViewModel.GRUPOS_BONIFICABLES_POR_DEFECTO);
            }
            Assert.AreEqual(10M, vm.BaseImponibleBonificable, "de vuelta a la reserva: COS y ACC");
        }

        [TestMethod]
        public void TextoGruposBonificables_EnsenaLosGruposReales_NoUnaListaFija()
        {
            // La etiqueta bajo la base bonificable decia "(grupos COS, ACC, PEL)" a pelo y se quedo
            // vieja al sacar la peluqueria (NestoAPI#466): ahora sale de la lista del servidor.
            var vm = CrearViewModel();
            try
            {
                PlantillaVentaViewModel.ActualizarGruposBonificables(new[] { "COS", "ACC" });
                Assert.AreEqual("(grupos COS, ACC)", vm.TextoGruposBonificables);

                PlantillaVentaViewModel.ActualizarGruposBonificables(new[] { "cos", "acc", "pel" });
                Assert.AreEqual("(grupos COS, ACC, PEL)", vm.TextoGruposBonificables);
            }
            finally
            {
                PlantillaVentaViewModel.ActualizarGruposBonificables(PlantillaVentaViewModel.GRUPOS_BONIFICABLES_POR_DEFECTO);
            }
        }

        [TestMethod]
        public void BaseImponibleBonificable_IgnoraGrupoPEL()
        {
            // NestoAPI#466 (Carlos, 09/09/26): la peluqueria no genera Ganavisiones. Antes sumaba.
            var vm = CrearViewModel();
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta
            {
                grupo = "PEL",
                cantidad = 1,
                precio = 1000M,
                descuento = 0M
            });

            decimal baseImponible = vm.BaseImponibleBonificable;

            Assert.AreEqual(0M, baseImponible, "1.000 EUR de peluqueria no dan derecho a ningun regalo");
        }

        [TestMethod]
        public void BaseImponibleBonificable_IgnoraGrupoAPA()
        {
            // Arrange
            var vm = CrearViewModel();
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta
            {
                grupo = "APA", // Aparatos no son bonificables
                cantidad = 1,
                precio = 500M,
                descuento = 0M
            });

            // Act
            decimal baseImponible = vm.BaseImponibleBonificable;

            // Assert
            Assert.AreEqual(0M, baseImponible);
        }

        [TestMethod]
        public void BaseImponibleBonificable_IgnoraGrupoOtros()
        {
            // Arrange
            var vm = CrearViewModel();
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta
            {
                grupo = "OTR",
                cantidad = 1,
                precio = 200M,
                descuento = 0M
            });

            // Act
            decimal baseImponible = vm.BaseImponibleBonificable;

            // Assert
            Assert.AreEqual(0M, baseImponible);
        }

        [TestMethod]
        public void BaseImponibleBonificable_SumaMultiplesGruposBonificables()
        {
            // Arrange
            var vm = CrearViewModel();
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta
            {
                grupo = "COS",
                cantidad = 1,
                precio = 30M,
                descuento = 0M
            });
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta
            {
                grupo = "ACC",
                cantidad = 1,
                precio = 40M,
                descuento = 0M
            });
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta
            {
                grupo = "PEL",
                cantidad = 1,
                precio = 30M,
                descuento = 0M
            });

            // Act
            decimal baseImponible = vm.BaseImponibleBonificable;

            // Assert
            Assert.AreEqual(70M, baseImponible); // 30 + 40; los 30 de PEL ya no cuentan (NestoAPI#466)
        }

        [TestMethod]
        public void BaseImponibleBonificable_ExcluyeNoBonificables()
        {
            // Arrange
            var vm = CrearViewModel();
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta
            {
                grupo = "COS",
                cantidad = 1,
                precio = 50M,
                descuento = 0M
            });
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta
            {
                grupo = "APA", // No bonificable
                cantidad = 1,
                precio = 500M,
                descuento = 0M
            });

            // Act
            decimal baseImponible = vm.BaseImponibleBonificable;

            // Assert
            Assert.AreEqual(50M, baseImponible); // Solo el COS
        }

        [TestMethod]
        public void BaseImponibleBonificable_AplicaDescuentoCorrectamente()
        {
            // Arrange
            var vm = CrearViewModel();
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta
            {
                grupo = "COS",
                cantidad = 1,
                precio = 100M,
                descuento = 0.10M // 10% descuento
            });

            // Act
            decimal baseImponible = vm.BaseImponibleBonificable;

            // Assert
            Assert.AreEqual(90M, baseImponible); // 100 - 10
        }

        [TestMethod]
        public void BaseImponibleBonificable_GrupoConEspacios_FuncionaCorrectamente()
        {
            // Arrange
            var vm = CrearViewModel();
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta
            {
                grupo = " COS ", // Con espacios
                cantidad = 1,
                precio = 100M,
                descuento = 0M
            });

            // Act
            decimal baseImponible = vm.BaseImponibleBonificable;

            // Assert
            Assert.AreEqual(100M, baseImponible);
        }

        [TestMethod]
        public void BaseImponibleBonificable_GrupoMinusculas_FuncionaCorrectamente()
        {
            // Arrange
            var vm = CrearViewModel();
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta
            {
                grupo = "cos", // Minúsculas
                cantidad = 1,
                precio = 100M,
                descuento = 0M
            });

            // Act
            decimal baseImponible = vm.BaseImponibleBonificable;

            // Assert
            Assert.AreEqual(100M, baseImponible);
        }

        [TestMethod]
        public void BaseImponibleBonificable_ListaVacia_DevuelveCero()
        {
            // Arrange
            var vm = CrearViewModel();
            // Lista vacía

            // Act
            decimal baseImponible = vm.BaseImponibleBonificable;

            // Assert
            Assert.AreEqual(0M, baseImponible);
        }

        #endregion

        #region GanavisionesDisponibles Tests

        [TestMethod]
        public void GanavisionesDisponibles_DiezEuros_DevuelveUno()
        {
            // Arrange
            var vm = CrearViewModel();
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta
            {
                grupo = "COS",
                cantidad = 1,
                precio = 10M,
                descuento = 0M
            });

            // Act
            int ganavisiones = vm.GanavisionesDisponibles;

            // Assert
            Assert.AreEqual(1, ganavisiones);
        }

        [TestMethod]
        public void GanavisionesDisponibles_NueveEuros_DevuelveCero()
        {
            // Arrange
            var vm = CrearViewModel();
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta
            {
                grupo = "COS",
                cantidad = 1,
                precio = 9.99M,
                descuento = 0M
            });

            // Act
            int ganavisiones = vm.GanavisionesDisponibles;

            // Assert
            Assert.AreEqual(0, ganavisiones);
        }

        [TestMethod]
        public void GanavisionesDisponibles_CienEuros_DevuelveDiez()
        {
            // Arrange
            var vm = CrearViewModel();
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta
            {
                grupo = "COS",
                cantidad = 1,
                precio = 100M,
                descuento = 0M
            });

            // Act
            int ganavisiones = vm.GanavisionesDisponibles;

            // Assert
            Assert.AreEqual(10, ganavisiones);
        }

        [TestMethod]
        public void GanavisionesDisponibles_TruncaDecimales()
        {
            // Arrange
            var vm = CrearViewModel();
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta
            {
                grupo = "COS",
                cantidad = 1,
                precio = 25M, // 2.5 Ganavisiones -> trunca a 2
                descuento = 0M
            });

            // Act
            int ganavisiones = vm.GanavisionesDisponibles;

            // Assert
            Assert.AreEqual(2, ganavisiones);
        }

        #endregion

        #region HayGanavisionesDisponibles Tests

        [TestMethod]
        public void HayGanavisionesDisponibles_ConGanavisiones_DevuelveTrue()
        {
            // Arrange
            var vm = CrearViewModel();
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta
            {
                grupo = "COS",
                cantidad = 1,
                precio = 10M,
                descuento = 0M
            });

            // Act
            bool hayGanavisiones = vm.HayGanavisionesDisponibles;

            // Assert
            Assert.IsTrue(hayGanavisiones);
        }

        [TestMethod]
        public void HayGanavisionesDisponibles_SinGanavisiones_DevuelveFalse()
        {
            // Arrange
            var vm = CrearViewModel();
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta
            {
                grupo = "COS",
                cantidad = 1,
                precio = 5M, // Solo 5€, no llega a 1 Ganavision
                descuento = 0M
            });

            // Act
            bool hayGanavisiones = vm.HayGanavisionesDisponibles;

            // Assert
            Assert.IsFalse(hayGanavisiones);
        }

        [TestMethod]
        public void HayGanavisionesDisponibles_ListaVacia_DevuelveFalse()
        {
            // Arrange
            var vm = CrearViewModel();

            // Act
            bool hayGanavisiones = vm.HayGanavisionesDisponibles;

            // Assert
            Assert.IsFalse(hayGanavisiones);
        }

        [TestMethod]
        public void HayGanavisionesDisponibles_SinProductosBonificablesEnTabla_DevuelveFalse()
        {
            // Arrange: Hay puntos disponibles pero no hay productos en la tabla Ganavisiones
            var vm = CrearViewModel(conProductosBonificables: false);
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta
            {
                grupo = "COS",
                cantidad = 1,
                precio = 100M, // 10 Ganavisiones disponibles
                descuento = 0M
            });

            // Act
            bool hayGanavisiones = vm.HayGanavisionesDisponibles;

            // Assert: False porque no hay productos bonificables en la tabla
            Assert.IsFalse(hayGanavisiones);
        }

        [TestMethod]
        public void HayGanavisionesDisponibles_ConProductosBonificablesEnTabla_DevuelveTrue()
        {
            // Arrange: Hay puntos disponibles Y hay productos en la tabla Ganavisiones
            var vm = CrearViewModel(conProductosBonificables: true);
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta
            {
                grupo = "COS",
                cantidad = 1,
                precio = 100M, // 10 Ganavisiones disponibles
                descuento = 0M
            });

            // Act
            bool hayGanavisiones = vm.HayGanavisionesDisponibles;

            // Assert: True porque hay puntos Y productos bonificables
            Assert.IsTrue(hayGanavisiones);
        }

        #endregion

        #region GanavisionesExcedidos Tests

        [TestMethod]
        public void GanavisionesExcedidos_SinRegalos_DevuelveFalse()
        {
            // Arrange
            var vm = CrearViewModel();
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta
            {
                grupo = "COS",
                cantidad = 1,
                precio = 100M,
                descuento = 0M
            });
            // No hay regalos seleccionados

            // Act
            bool excedidos = vm.GanavisionesExcedidos;

            // Assert
            Assert.IsFalse(excedidos);
        }

        #endregion

        #region PuedePasarDePaginaRegalos Tests

        [TestMethod]
        public void PuedePasarDePaginaRegalos_SinExceder_DevuelveTrue()
        {
            // Arrange
            var vm = CrearViewModel();
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta
            {
                grupo = "COS",
                cantidad = 1,
                precio = 100M,
                descuento = 0M
            });

            // Act
            bool puedePasar = vm.PuedePasarDePaginaRegalos;

            // Assert
            Assert.IsTrue(puedePasar);
        }

        #endregion

        #region FASE 8: ListaRegalosSeleccionados Tests

        [TestMethod]
        public void ListaRegalosSeleccionados_ConListaNull_DevuelveListaVacia()
        {
            // Arrange
            var vm = CrearViewModel();
            // ListaProductosBonificables no se ha inicializado (es null)

            // Act
            var regalos = vm.ListaRegalosSeleccionados;

            // Assert
            Assert.IsNotNull(regalos);
            Assert.AreEqual(0, regalos.Count);
        }

        [TestMethod]
        public void ListaRegalosSeleccionados_SoloDevuelveRegalosConCantidadMayorQueCero()
        {
            // Arrange
            var vm = CrearViewModel();
            vm.ListaProductosBonificables = new System.Collections.ObjectModel.ObservableCollection<LineaRegalo>
            {
                new LineaRegalo { producto = "PROD1", texto = "Producto 1", precio = 10M, cantidad = 0 },
                new LineaRegalo { producto = "PROD2", texto = "Producto 2", precio = 20M, cantidad = 2 },
                new LineaRegalo { producto = "PROD3", texto = "Producto 3", precio = 15M, cantidad = 1 }
            };

            // Act
            var regalos = vm.ListaRegalosSeleccionados;

            // Assert
            Assert.AreEqual(2, regalos.Count);
            Assert.IsTrue(regalos.Any(r => r.producto == "PROD2"));
            Assert.IsTrue(regalos.Any(r => r.producto == "PROD3"));
            Assert.IsFalse(regalos.Any(r => r.producto == "PROD1"));
        }

        [TestMethod]
        public void ListaRegalosSeleccionados_ListaVacia_DevuelveListaVacia()
        {
            // Arrange
            var vm = CrearViewModel();
            vm.ListaProductosBonificables = new System.Collections.ObjectModel.ObservableCollection<LineaRegalo>();

            // Act
            var regalos = vm.ListaRegalosSeleccionados;

            // Assert
            Assert.IsNotNull(regalos);
            Assert.AreEqual(0, regalos.Count);
        }

        #endregion

        #region FASE 8: Texto Bonificado Tests

        [TestMethod]
        public void TextoBonificado_SeAñadeSufijo()
        {
            // Este test documenta el comportamiento esperado de PrepararPedido
            // El texto del regalo debe terminar con " (BONIFICADO)"
            string textoOriginal = "Champú anticaspa";
            string textoEsperado = "Champú anticaspa (BONIFICADO)";

            string textoBonificado = textoOriginal + " (BONIFICADO)";

            Assert.AreEqual(textoEsperado, textoBonificado);
        }

        [TestMethod]
        public void TextoBonificado_SeTruncaA50Caracteres()
        {
            // Este test documenta el comportamiento de truncado
            // Textos muy largos se truncan a 50 caracteres
            string textoOriginal = "Este es un nombre de producto muy largo que excede el límite";
            string textoBonificado = textoOriginal + " (BONIFICADO)";

            if (textoBonificado.Length > 50)
            {
                textoBonificado = textoBonificado.Substring(0, 50);
            }

            Assert.AreEqual(50, textoBonificado.Length);
            Assert.IsTrue(textoBonificado.StartsWith("Este es un nombre de producto muy largo que excede"));
        }

        #endregion

        #region FASE 9: ValidarServirJunto Tests

        [TestMethod]
        public void ValidarServirJuntoRequest_ConstruyeCorrectamente()
        {
            // Arrange & Act
            var request = new ValidarServirJuntoRequest
            {
                Almacen = "ALG",
                ProductosBonificados = new System.Collections.Generic.List<string> { "PROD1", "PROD2" }
            };

            // Assert
            Assert.AreEqual("ALG", request.Almacen);
            Assert.AreEqual(2, request.ProductosBonificados.Count);
            Assert.IsTrue(request.ProductosBonificados.Contains("PROD1"));
            Assert.IsTrue(request.ProductosBonificados.Contains("PROD2"));
        }

        [TestMethod]
        public void ValidarServirJuntoResponse_PuedeDesmarcar_True()
        {
            // Arrange & Act
            var response = new ValidarServirJuntoResponse
            {
                PuedeDesmarcar = true,
                ProductosProblematicos = new System.Collections.Generic.List<ProductoSinStockDTO>(),
                Mensaje = null
            };

            // Assert
            Assert.IsTrue(response.PuedeDesmarcar);
            Assert.AreEqual(0, response.ProductosProblematicos.Count);
            Assert.IsNull(response.Mensaje);
        }

        [TestMethod]
        public void ValidarServirJuntoResponse_NoPuedeDesmarcar_ConMensaje()
        {
            // Arrange & Act
            var response = new ValidarServirJuntoResponse
            {
                PuedeDesmarcar = false,
                ProductosProblematicos = new System.Collections.Generic.List<ProductoSinStockDTO>
                {
                    new ProductoSinStockDTO { ProductoId = "PROD1", ProductoNombre = "Producto 1", AlmacenConStock = "REI" }
                },
                Mensaje = "No se puede desmarcar porque PROD1 no tiene stock en ALG"
            };

            // Assert
            Assert.IsFalse(response.PuedeDesmarcar);
            Assert.AreEqual(1, response.ProductosProblematicos.Count);
            Assert.IsNotNull(response.Mensaje);
            Assert.IsTrue(response.Mensaje.Contains("PROD1"));
        }

        [TestMethod]
        public void ProductoSinStockDTO_AlmacenConStock_NullCuandoNoHayStock()
        {
            // Este test documenta que si el producto no tiene stock en ningún almacén,
            // AlmacenConStock será null
            var producto = new ProductoSinStockDTO
            {
                ProductoId = "PROD1",
                ProductoNombre = "Producto sin stock",
                AlmacenConStock = null
            };

            Assert.IsNull(producto.AlmacenConStock);
        }

        // NestoAPI#187 / Nesto#354: el request gana 5 campos del pedido para que el
        // backend pueda calcular si aplica comisión contra reembolso. El response
        // gana Aviso (string) con el texto a mostrar como confirmación al usuario.

        [TestMethod]
        public void ValidarServirJuntoRequest_DatosPedido_SeSerializan()
        {
            var request = new ValidarServirJuntoRequest
            {
                Almacen = "ALG",
                FormaPago = "EFC",
                PlazosPago = "30",
                CCC = "ES0012345678901234567890",
                PeriodoFacturacion = "NOR",
                NotaEntrega = false
            };

            Assert.AreEqual("EFC", request.FormaPago);
            Assert.AreEqual("30", request.PlazosPago);
            Assert.AreEqual("ES0012345678901234567890", request.CCC);
            Assert.AreEqual("NOR", request.PeriodoFacturacion);
            Assert.IsFalse(request.NotaEntrega.Value);
        }

        [TestMethod]
        public void ValidarServirJuntoRequest_SinDatosPedido_CamposSonNull()
        {
            // Retrocompat: los 5 campos son opcionales. Si el cliente no los rellena,
            // llegan null al backend y el aviso no se genera.
            var request = new ValidarServirJuntoRequest
            {
                Almacen = "ALG"
            };

            Assert.IsNull(request.FormaPago);
            Assert.IsNull(request.PlazosPago);
            Assert.IsNull(request.CCC);
            Assert.IsNull(request.PeriodoFacturacion);
            Assert.IsFalse(request.NotaEntrega.HasValue);
        }

        [TestMethod]
        public void ValidarServirJuntoResponse_ConAviso_SePropaga()
        {
            var response = new ValidarServirJuntoResponse
            {
                PuedeDesmarcar = true,
                ProductosProblematicos = new System.Collections.Generic.List<ProductoSinStockDTO>(),
                Mensaje = null,
                Aviso = "Si desmarcas Servir Junto, se aplicará una comisión de contra reembolso por cada envío"
            };

            Assert.IsTrue(response.PuedeDesmarcar);
            Assert.IsNotNull(response.Aviso);
            Assert.IsTrue(response.Aviso.Contains("comisión"));
        }

        [TestMethod]
        public void ValidarServirJuntoResponse_SinAviso_EsNull()
        {
            // Pedido que no es contra reembolso: el servidor no pone Aviso.
            var response = new ValidarServirJuntoResponse
            {
                PuedeDesmarcar = true,
                ProductosProblematicos = new System.Collections.Generic.List<ProductoSinStockDTO>(),
                Mensaje = null
            };

            Assert.IsNull(response.Aviso);
        }

        #endregion

        /*
         * TESTS E2E PENDIENTES (requieren integración completa):
         *
         * 1. PrepararPedido_SinRegalos_NoAñadeLineasBonificadas
         *    - Crear pedido sin pasar por SeleccionRegalos
         *    - Verificar que no hay líneas con DescuentoLinea = 1
         *
         * 2. PrepararPedido_ConRegalos_AñadeLineasConDescuento100
         *    - Crear pedido con regalos seleccionados
         *    - Verificar que las líneas de regalo tienen DescuentoLinea = 1
         *    - Verificar que las líneas tienen texto con "(BONIFICADO)"
         *
         * 3. ValidadorGanavisiones_Backend_ValidaCorrectamente
         *    - Crear pedido con regalos dentro del límite -> se crea OK
         *    - Crear pedido excediendo Ganavisiones -> validador rechaza
         */

        #region Issue #345 - textoStocksPorAlmacen debe usar cantidadDisponible, no stock real

        [TestMethod]
        public void LineaRegalo_TextoStocksPorAlmacen_UsaCantidadDisponibleNoStockReal()
        {
            // Caso del issue #345: producto con stock real > 0 pero todo reservado (disponible = 0).
            // La lista de Ganavisiones debe mostrar lo disponible, igual que hace Selección de Productos,
            // para que el vendedor no ofrezca un regalo que en realidad no puede entregar.
            var regalo = new LineaRegalo
            {
                stocks = new List<StockAlmacenDTO>
                {
                    new StockAlmacenDTO { almacen = "ALG", stock = 6, cantidadDisponible = 0 },
                    new StockAlmacenDTO { almacen = "REI", stock = 0, cantidadDisponible = 0 },
                    new StockAlmacenDTO { almacen = "ALC", stock = 1, cantidadDisponible = 1 }
                }
            };

            Assert.AreEqual("ALG:0 | REI:0 | ALC:1", regalo.textoStocksPorAlmacen);
        }

        [TestMethod]
        public void LineaRegalo_TextoStocksPorAlmacen_SinStocks_DevuelveVacio()
        {
            var regalo = new LineaRegalo
            {
                stocks = new List<StockAlmacenDTO>()
            };

            Assert.AreEqual(string.Empty, regalo.textoStocksPorAlmacen);
        }

        [TestMethod]
        public void LineaRegalo_TextoStocksPorAlmacen_StocksNull_DevuelveVacio()
        {
            var regalo = new LineaRegalo
            {
                stocks = null
            };

            Assert.AreEqual(string.Empty, regalo.textoStocksPorAlmacen);
        }

        #region NestoAPI#938 - lo que hay en el almacén y lo que viene de camino

        private static LineaRegalo RegaloCon(params StockAlmacenDTO[] stocks) => new LineaRegalo { producto = "PROD1", stocks = stocks.ToList() };

        private static StockAlmacenDTO Stock(string almacen, int enAlmacen, int deCamino, int fisico) => new StockAlmacenDTO
        {
            almacen = almacen, stock = fisico, cantidadDisponible = enAlmacen + deCamino, disponibleEnAlmacen = enAlmacen, disponibleDeCamino = deCamino
        };

        [TestMethod]
        public void LineaRegalo_SoloEnElAlmacen_ComoSiempre()
        {
            LineaRegalo regalo = RegaloCon(Stock("ALG", 1, 0, 1), Stock("REI", 0, 0, 0));

            Assert.AreEqual("ALG:1 | REI:0", regalo.textoStocksPorAlmacen);
            Assert.AreEqual("1 und. disponible", regalo.textoUnidadesDisponibles);
            Assert.AreEqual(Brushes.Green, regalo.colorStock);
        }

        [TestMethod]
        public void LineaRegalo_SoloDeCamino_NoDiceSinStock()
        {
            // Novedad 1734: ninguna sede la tiene en la estantería, pero viene en la reposición y se puede elegir
            LineaRegalo regalo = RegaloCon(Stock("ALG", 0, 1, 0), Stock("REI", 0, 0, 0), Stock("ALC", 0, 0, 0));
            regalo.cantidad = 1;

            Assert.AreEqual("ALG: 0 (+1 de camino) | REI:0 | ALC:0", regalo.textoStocksPorAlmacen);
            Assert.AreEqual("1 und. de camino", regalo.textoUnidadesDisponibles);
            Assert.AreEqual(Brushes.Green, regalo.colorStock);
            Assert.AreEqual(Brushes.Green, regalo.colorEstado);

            regalo.cantidad = 2;
            Assert.AreEqual("Solo 1 und. de camino", regalo.textoUnidadesDisponibles);
            Assert.AreEqual(Brushes.Orange, regalo.colorStock);
        }

        [TestMethod]
        public void LineaRegalo_ParteEnElAlmacenYParteDeCamino_DiceLasDos()
        {
            LineaRegalo regalo = RegaloCon(Stock("ALG", 2, 1, 2), Stock("REI", 1, 0, 1));

            Assert.AreEqual("ALG: 2 (+1 de camino) | REI:1", regalo.textoStocksPorAlmacen);
            Assert.AreEqual("4 und. disponibles (1 de camino)", regalo.textoUnidadesDisponibles);
            Assert.AreEqual(4, regalo.DisponibleTotal);
        }

        [TestMethod]
        public void LineaRegalo_ConUnaApiAnterior_SinLosCampos_CuentaElDisponible()
        {
            var stocks = Newtonsoft.Json.JsonConvert.DeserializeObject<List<StockAlmacenDTO>>("[{\"almacen\":\"ALG\",\"stock\":6,\"cantidadDisponible\":3}]");
            LineaRegalo regalo = RegaloCon(stocks.Single());

            Assert.IsNull(stocks[0].disponibleDeCamino);
            Assert.AreEqual("ALG:3", regalo.textoStocksPorAlmacen);
            Assert.AreEqual("3 und. disponibles", regalo.textoUnidadesDisponibles);
        }

        [TestMethod]
        public void LineaRegalo_ConStockPeroTodoReservado_DiceSinStock()
        {
            LineaRegalo regalo = RegaloCon(Stock("ALG", 0, 0, 6));

            Assert.AreEqual("Sin stock", regalo.textoUnidadesDisponibles);
            Assert.AreEqual(Brushes.Red, regalo.colorStock);
        }

        [TestMethod]
        public void LineaPlantillaVenta_SinLosCampos_ElTextoDeSiempre()
        {
            var linea = new LineaPlantillaVenta { stocks = new List<StockAlmacenDTO> { new StockAlmacenDTO { almacen = "ALG", stock = 6, cantidadDisponible = 5 } } };

            Assert.AreEqual("ALG:5", linea.textoStocksPorAlmacen);
        }

        #endregion

        [TestMethod]
        public void LineaRegalo_Bloqueado_NoSePuedeSeleccionar()
        {
            // Nesto#370: un regalo bloqueado no es seleccionable y la cantidad se fuerza a 0.
            var regalo = new LineaRegalo
            {
                producto = "PROD1",
                importeParaDesbloquear = 50M,
                bloqueado = true
            };

            Assert.IsFalse(regalo.puedeSeleccionar);

            regalo.cantidad = 3; // intento de selección

            Assert.AreEqual(0, regalo.cantidad);
        }

        [TestMethod]
        public void LineaRegalo_Bloqueado_MuestraEtiquetaDeDesbloqueoYCuadradoRojo()
        {
            // Nesto#370: el bloqueado muestra el mensaje de desbloqueo (en su etiqueta propia, ancha)
            // y el cuadrado del indicador en rojo.
            var regalo = new LineaRegalo
            {
                producto = "PROD1",
                importeParaDesbloquear = 50M,
                bloqueado = true,
                stocks = new List<StockAlmacenDTO>
                {
                    new StockAlmacenDTO { almacen = "ALG", stock = 10, cantidadDisponible = 10 }
                }
            };

            Assert.AreEqual(Visibility.Visible, regalo.desbloqueoVisible);
            StringAssert.Contains(regalo.textoDesbloqueo, "desbloquear");
            Assert.AreEqual(Brushes.Red, regalo.colorEstado);
        }

        [TestMethod]
        public void LineaRegalo_NoBloqueado_SinEtiquetaDesbloqueoYCuadradoVerde()
        {
            var regalo = new LineaRegalo
            {
                producto = "PROD1",
                bloqueado = false,
                stocks = new List<StockAlmacenDTO>
                {
                    new StockAlmacenDTO { almacen = "ALG", stock = 10, cantidadDisponible = 10 }
                }
            };

            Assert.AreEqual(Visibility.Collapsed, regalo.desbloqueoVisible);
            Assert.AreEqual(string.Empty, regalo.textoDesbloqueo);
            Assert.AreEqual(Brushes.Green, regalo.colorEstado);
        }

        [TestMethod]
        public void LineaRegalo_NoBloqueado_SeSeleccionaNormalmente()
        {
            var regalo = new LineaRegalo
            {
                producto = "PROD1",
                bloqueado = false
            };

            Assert.IsTrue(regalo.puedeSeleccionar);

            regalo.cantidad = 3;

            Assert.AreEqual(3, regalo.cantidad);
        }

        #endregion
    }
}

using CommunityToolkit.Mvvm.Messaging;
using ControlesUsuario.Dialogs;
using ControlesUsuario.Models;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Modulos.PedidoVenta;
using Nesto.Modulos.PlantillaVenta;
using System;
using System.Collections.ObjectModel;
using System.Reflection;
using System.Threading.Tasks;

namespace PlantillaVentaTests
{
    /// <summary>
    /// Caso 931892 (Carlos, 30/11/26): en un pedido nuevo, mientras el usuario no elija la fecha de entrega, la fecha es
    /// SIEMPRE la mínima que da el servidor para el cliente, la dirección (ruta) y el almacén actuales; si la elige (un día
    /// posterior a la mínima), se respeta mientras no quede por debajo. Antes, cuando la mínima bajaba (otra dirección,
    /// otro almacén) la fecha se quedaba en la de antes, y al cambiar de dirección ni siquiera se volvía a pedir.
    /// </summary>
    [TestClass]
    public class FechaEntregaSigueLaMinimaPlantillaTests
    {
        // 02/12/26: fechas relativas a hoy y SIEMPRE futuras. El estado de la plantilla empieza con la fecha de entrega en
        // Date.Today; con fechas fijas (27/11-03/12/26), en cuanto pasaban dejaban de ser posteriores a esa fecha inicial y el
        // test del borrador fallaba según el día en que se ejecutase. Los nombres siguen siendo los días de la semana de verdad.
        private static readonly DateTime VIERNES = PrimerViernesDentroDeUnaSemana();
        private static readonly DateTime LUNES = VIERNES.AddDays(3);
        private static readonly DateTime MARTES = VIERNES.AddDays(4);
        private static readonly DateTime JUEVES = VIERNES.AddDays(6);

        private static DateTime PrimerViernesDentroDeUnaSemana()
        {
            DateTime dia = DateTime.Today.AddDays(7);
            while (dia.DayOfWeek != DayOfWeek.Friday)
            {
                dia = dia.AddDays(1);
            }
            return dia;
        }

        private IPlantillaVentaService _servicio;
        private IServicioDialogos _dialogos;

        private PlantillaVentaViewModel CrearViewModel()
        {
            _servicio = A.Fake<IPlantillaVentaService>();
            _dialogos = A.Fake<IServicioDialogos>();
            IConfiguracion configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.LeerParametroSync(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.AlmacenRuta)).Returns("ALG");
            var vm = new PlantillaVentaViewModel(A.Fake<IAbridorPedidos>(), A.Fake<IServicioNavegacion>(), configuracion, _servicio,
                new WeakReferenceMessenger(), _dialogos, A.Fake<IPedidoVentaService>(), A.Fake<IBorradorPlantillaVentaService>(),
                A.Fake<IServicioAutenticacion>());
            vm.ListaFiltrableProductos.ListaOriginal = new ObservableCollection<IFiltrableItem>();
            return vm;
        }

        private void MinimaPorRuta(string ruta, DateTime fecha) =>
            A.CallTo(() => _servicio.CalcularFechaEntrega(A<DateTime>._, ruta, A<string>._)).Returns(Task.FromResult(fecha));

        private static DireccionesEntregaCliente Direccion(string contacto, string ruta) =>
            new DireccionesEntregaCliente { contacto = contacto, ruta = ruta, codigoPostal = "15001" };

        // --- La mínima baja ---

        [TestMethod]
        public void LaMinimaBaja_SinElegirLaFecha_LaFechaBajaConElla()
        {
            var vm = CrearViewModel();
            vm.fechaMinimaEntrega = MARTES;
            Assert.AreEqual(MARTES, vm.fechaEntrega);

            vm.fechaMinimaEntrega = LUNES;

            Assert.AreEqual(LUNES, vm.fechaEntrega, "Pudiendo servir el lunes, no se deja el martes de antes");
            Assert.IsFalse(vm.FechaEntregaElegidaAMano);
        }

        [TestMethod]
        public void LaMinimaBaja_ConUnaFechaElegidaAMano_SeRespeta()
        {
            var vm = CrearViewModel();
            vm.fechaMinimaEntrega = LUNES;
            vm.fechaEntrega = JUEVES; // la vista: el cliente lo quiere el jueves

            vm.fechaMinimaEntrega = VIERNES;

            Assert.AreEqual(JUEVES, vm.fechaEntrega);
            Assert.IsTrue(vm.FechaEntregaElegidaAMano);
        }

        [TestMethod]
        public void ElegirLaMinimaEsLoAntesPosible_VuelveASeguirla()
        {
            var vm = CrearViewModel();
            vm.fechaMinimaEntrega = LUNES;
            vm.fechaEntrega = JUEVES;
            vm.fechaEntrega = LUNES; // se lo piensa y vuelve a la mínima

            vm.fechaMinimaEntrega = VIERNES;

            Assert.IsFalse(vm.FechaEntregaElegidaAMano);
            Assert.AreEqual(VIERNES, vm.fechaEntrega);
        }

        [TestMethod]
        public void LaMinimaSubePorEncimaDeLaElegida_SeQuedaEnLaMinimaYDespuesLaSigue()
        {
            var vm = CrearViewModel();
            vm.fechaMinimaEntrega = VIERNES;
            vm.fechaEntrega = LUNES;

            vm.fechaMinimaEntrega = MARTES;
            Assert.AreEqual(MARTES, vm.fechaEntrega);

            vm.fechaMinimaEntrega = VIERNES;
            Assert.AreEqual(VIERNES, vm.fechaEntrega, "La elegida ya no valía: desde que subió la mínima, la sigue");
        }

        [TestMethod]
        public void LaMismaFechaConOtraHora_NoCuentaComoElegida()
        {
            // Xceed completa la hora con la actual al teclear o al perder el foco: el día es el mismo, no es una elección
            var vm = CrearViewModel();
            vm.fechaMinimaEntrega = MARTES;

            vm.fechaEntrega = MARTES.AddHours(13).AddMinutes(42);
            vm.fechaMinimaEntrega = LUNES;

            Assert.IsFalse(vm.FechaEntregaElegidaAMano);
            Assert.AreEqual(LUNES, vm.fechaEntrega);
        }

        [TestMethod]
        public void LaMinimaBaja_RestaurandoUnBorrador_SeQuedaLaDelBorrador()
        {
            // El borrador (y el «Modificar con la plantilla», que va por borrador) manda con su fecha, como hasta ahora
            var vm = CrearViewModel();
            typeof(PlantillaVentaViewModel).GetField("_borradorEnRestauracion", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(vm, new BorradorPlantillaVenta { FechaEntrega = MARTES });
            vm.fechaMinimaEntrega = MARTES;

            vm.fechaMinimaEntrega = LUNES;

            Assert.AreEqual(MARTES, vm.fechaEntrega);
        }

        // --- Al cambiar de dirección se vuelve a pedir la mínima ---

        [TestMethod]
        public void CambiarDeDireccion_ConOtraRuta_LaFechaEsLaMinimaDeLaRutaNueva()
        {
            var vm = CrearViewModel();
            MinimaPorRuta("16", MARTES);
            MinimaPorRuta("00", LUNES);

            vm.direccionEntregaSeleccionada = Direccion("0", "16");
            Assert.AreEqual(MARTES, vm.fechaEntrega);

            vm.direccionEntregaSeleccionada = Direccion("1", "00");

            Assert.AreEqual(LUNES, vm.fechaMinimaEntrega);
            Assert.AreEqual(LUNES, vm.fechaEntrega, "Antes se quedaba el martes de la dirección anterior");
        }

        [TestMethod]
        public void LaMismaRuta_NoSeVuelveAPedirLaMinima()
        {
            // El setter de la dirección se reasigna varias veces al añadir líneas (Nesto#362): no es un cambio de ruta
            var vm = CrearViewModel();
            MinimaPorRuta("00", LUNES);

            vm.direccionEntregaSeleccionada = Direccion("0", "00");
            vm.direccionEntregaSeleccionada = Direccion("0", "00 ");

            A.CallTo(() => _servicio.CalcularFechaEntrega(A<DateTime>._, A<string>._, A<string>._)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void UnaRespuestaLentaDeLaDireccionAnterior_NoPisaLaDeLaActual()
        {
            var vm = CrearViewModel();
            var lenta = new TaskCompletionSource<DateTime>();
            A.CallTo(() => _servicio.CalcularFechaEntrega(A<DateTime>._, "16", A<string>._)).Returns(lenta.Task);
            MinimaPorRuta("00", LUNES);

            vm.direccionEntregaSeleccionada = Direccion("0", "16"); // su respuesta no ha llegado
            vm.direccionEntregaSeleccionada = Direccion("1", "00");
            Assert.AreEqual(LUNES, vm.fechaEntrega);

            lenta.SetResult(MARTES); // llega tarde la de la dirección anterior (sin contexto, la continuación corre aquí mismo)

            Assert.AreEqual(LUNES, vm.fechaMinimaEntrega, "Manda la petición de la dirección elegida, no la que llega la última");
            Assert.AreEqual(LUNES, vm.fechaEntrega);
        }

        [TestMethod]
        public void SiFallaLaApi_NoSeTocaLaFecha()
        {
            var vm = CrearViewModel();
            vm.fechaMinimaEntrega = LUNES;
            A.CallTo(() => _servicio.CalcularFechaEntrega(A<DateTime>._, A<string>._, A<string>._))
                .Returns(Task.FromException<DateTime>(new Exception("Se ha producido un error al calcular la fecha de entrega")));

            vm.direccionEntregaSeleccionada = Direccion("0", "00");

            Assert.AreEqual(LUNES, vm.fechaMinimaEntrega);
            Assert.AreEqual(LUNES, vm.fechaEntrega, "Antes, al cambiar de almacén, la fecha se quedaba en 01/01/0001");
            A.CallTo(() => _dialogos.ShowError(A<string>._)).MustHaveHappened();
        }
    }
}

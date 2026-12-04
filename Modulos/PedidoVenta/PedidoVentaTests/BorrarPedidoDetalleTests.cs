using CommunityToolkit.Mvvm.Messaging;
using ControlesUsuario.Dialogs;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Events;
using Nesto.Models;
using Nesto.Modulos.PedidoVenta;
using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using static Nesto.Modulos.PedidoVenta.PedidoVentaModel;

namespace PedidoVentaTests
{
    /// <summary>
    /// Novedades 1283 (Laura): «Borrar pedido» en el menú «Más» del detalle del pedido, como en Nesto viejo.
    /// </summary>
    [TestClass]
    public class BorrarPedidoDetalleTests
    {
        private IServicioDialogos dialogos;
        private IPedidoVentaService servicio;
        private IMessenger messenger;
        private DetallePedidoViewModel vm;

        [TestInitialize]
        public void Preparar()
        {
            dialogos = A.Fake<IServicioDialogos>();
            servicio = A.Fake<IPedidoVentaService>();
            messenger = new WeakReferenceMessenger();
            vm = new DetallePedidoViewModel(A.Fake<IServicioNavegacion>(), A.Fake<IConfiguracion>(), servicio, messenger,
                dialogos, A.Fake<IAbridorPedidos>(), A.Fake<IServicioAutenticacion>());
            vm.pedido = new PedidoVentaWrapper(new PedidoVentaDTO { empresa = "1", numero = 930001, cliente = "15191", contacto = "0" });
        }

        [TestMethod]
        public void SeOfreceConUnPedidoCargado_YNoSinPedido()
        {
            Assert.IsTrue(vm.PuedeBorrarPedido);
            Assert.IsTrue(vm.BorrarPedidoCommand.CanExecute(null));

            var nuevo = new DetallePedidoViewModel(A.Fake<IServicioNavegacion>(), A.Fake<IConfiguracion>(), servicio, messenger,
                dialogos, A.Fake<IAbridorPedidos>(), A.Fake<IServicioAutenticacion>());
            Assert.IsFalse(nuevo.PuedeBorrarPedido, "Sin pedido no hay nada que borrar");
        }

        [TestMethod]
        public void LaPreguntaLlevaElNumeroYElCliente()
        {
            Assert.AreEqual("¿Desea borrar el pedido 930001 del cliente 15191/0 (EL EDÉN)? Se borra entero, con todas sus líneas, y no se puede deshacer.",
                DetallePedidoViewModel.PreguntaBorrarPedido(930001, "15191  ", "0  ", "EL EDÉN"));
        }

        [TestMethod]
        public async Task DiceQueNo_NoSeBorraNada()
        {
            A.CallTo(() => dialogos.ShowConfirmationAnswer(A<string>._, A<string>._, A<bool>._)).Returns(false);

            await vm.BorrarPedidoAsync();

            A.CallTo(() => dialogos.ShowConfirmationAnswer(DetallePedidoViewModel.TITULO_BORRAR_PEDIDO, A<string>.That.Contains("930001"), true)).MustHaveHappenedOnceExactly();
            A.CallTo(() => servicio.BorrarPedido(A<string>._, A<int>._, A<bool>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task DiceQueSi_LoBorraYAvisaALasListas()
        {
            A.CallTo(() => dialogos.ShowConfirmationAnswer(A<string>._, A<string>._, true)).Returns(true);
            PedidoBorradoMensaje recibido = null;
            messenger.Register<PedidoBorradoMensaje>(this, (r, m) => recibido = m);

            await vm.BorrarPedidoAsync();

            A.CallTo(() => servicio.BorrarPedido("1", 930001, false)).MustHaveHappenedOnceExactly();
            Assert.IsNotNull(recibido);
            Assert.AreEqual(930001, recibido.Numero);
            Assert.AreEqual("1", recibido.Empresa);
        }

        [TestMethod]
        public async Task LaApiLoRechaza_SeEnsenaSuMensajeTalCual_YNoSeAvisa()
        {
            A.CallTo(() => dialogos.ShowConfirmationAnswer(A<string>._, A<string>._, true)).Returns(true);
            A.CallTo(() => servicio.BorrarPedido(A<string>._, A<int>._, A<bool>._)).ThrowsAsync(new Exception("El pedido 930001 tiene picking: no se puede borrar."));
            bool avisado = false;
            messenger.Register<PedidoBorradoMensaje>(this, (r, m) => avisado = true);

            await vm.BorrarPedidoAsync();

            A.CallTo(() => dialogos.ShowError("El pedido 930001 tiene picking: no se puede borrar.")).MustHaveHappenedOnceExactly();
            Assert.IsFalse(avisado);
            Assert.IsTrue(vm.PuedeBorrarPedido, "Se puede volver a intentar");
        }

        [TestMethod]
        public async Task JustificaInscripciones_SePreguntaYSeRepiteConelParametro()
        {
            const string PREGUNTA = "El pedido 930001 justifica la inscripción de 15191/0 en «Lifting Coreano». ¿Quiere seguir?";
            A.CallTo(() => dialogos.ShowConfirmationAnswer(DetallePedidoViewModel.TITULO_BORRAR_PEDIDO, A<string>._, true)).Returns(true);
            A.CallTo(() => dialogos.ShowConfirmationAnswer(InscripcionesEventoAnularException.TITULO, PREGUNTA, true)).Returns(true);
            A.CallTo(() => servicio.BorrarPedido("1", 930001, false)).ThrowsAsync(new InscripcionesEventoAnularException(PREGUNTA));

            await vm.BorrarPedidoAsync();

            A.CallTo(() => servicio.BorrarPedido("1", 930001, true)).MustHaveHappenedOnceExactly();
            A.CallTo(() => dialogos.ShowError(A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task JustificaInscripciones_DiceQueNo_NoSeBorra()
        {
            A.CallTo(() => dialogos.ShowConfirmationAnswer(DetallePedidoViewModel.TITULO_BORRAR_PEDIDO, A<string>._, true)).Returns(true);
            A.CallTo(() => servicio.BorrarPedido("1", 930001, false)).ThrowsAsync(new InscripcionesEventoAnularException("¿Quiere seguir?"));

            await vm.BorrarPedidoAsync();

            A.CallTo(() => servicio.BorrarPedido("1", 930001, true)).MustNotHaveHappened();
        }

        [TestMethod]
        public void Ruta_YErrores()
        {
            Assert.AreEqual("PedidosVenta?empresa=1&numero=930001", PedidoVentaService.RutaBorrarPedido("1  ", 930001, false));
            Assert.AreEqual("PedidosVenta?empresa=1&numero=930001&anularInscripcionesEventos=true", PedidoVentaService.RutaBorrarPedido("1", 930001, true));
            StringAssert.Contains(PedidoVentaService.ErrorBorrarPedido(404, "", 930001).Message, "ya no existe");
            Assert.AreEqual("No se puede borrar: tiene albarán.", PedidoVentaService.ErrorBorrarPedido(400, "{\"Message\":\"No se puede borrar: tiene albarán.\"}", 930001).Message);
            Assert.IsInstanceOfType(PedidoVentaService.ErrorBorrarPedido(409,
                "{\"error\":{\"code\":\"PEDIDO_JUSTIFICA_INSCRIPCIONES_EVENTO\",\"message\":\"¿Quiere seguir?\"}}", 930001), typeof(InscripcionesEventoAnularException));
        }

        private (ListaPedidosVentaViewModel lista, IServicioNavegacion navegacion) ListaCon(params int[] numeros)
        {
            var servicioLista = A.Fake<IPedidoVentaService>();
            var navegacion = A.Fake<IServicioNavegacion>();
            var lista = new ListaPedidosVentaViewModel(A.Fake<IConfiguracion>(), servicioLista, messenger, A.Fake<IServicioDialogos>(), A.Fake<IServicioNavegacion>());
            lista.NavegacionAmbito = navegacion;
            A.CallTo(() => servicioLista.cargarListaPedidos(A<string>._, A<bool>._, A<bool>._, A<bool>._)).Returns(
                new ObservableCollection<ResumenPedido>(numeros.Select(n => new ResumenPedido { empresa = "1", numero = n, cliente = "1000" + n % 2 })));
            lista.cmdCargarListaPedidos.Execute(null);
            return (lista, navegacion);
        }

        private static int[] Numeros(ObservableCollection<IFiltrableItem> coleccion) =>
            coleccion.Cast<ResumenPedido>().Select(p => p.numero).ToArray();

        private static void Elegir(ListaPedidosVentaViewModel lista, int numero) =>
            lista.ListaPedidos.ElementoSeleccionado = lista.ListaPedidos.Lista.Cast<ResumenPedido>().Single(p => p.numero == numero);

        [TestMethod]
        public void LaLista_QuitaElPedidoBorrado_YEligeElSiguiente()
        {
            var (lista, navegacion) = ListaCon(930001, 930002, 930003);
            Elegir(lista, 930001);

            messenger.Send(new PedidoBorradoMensaje("1", 930001));

            CollectionAssert.AreEqual(new[] { 930002, 930003 }, Numeros(lista.ListaPedidos.Lista));
            Assert.IsFalse(lista.ListaPedidos.ListaOriginal.Cast<ResumenPedido>().Any(p => p.numero == 930001));
            Assert.AreEqual(930002, ((ResumenPedido)lista.ListaPedidos.ElementoSeleccionado).numero, "Sugerencia 1558: se elige el siguiente");
            A.CallTo(() => navegacion.RequestNavigate("DetallePedidoRegion", "DetallePedidoView", A<ParametrosNavegacion>.That.Matches(
                p => p.GetValue<ResumenPedido>("resumenPedidoParameter").numero == 930002))).MustHaveHappened();
        }

        [TestMethod]
        public void LaLista_SiEraElUltimo_EligeElAnterior()
        {
            var (lista, _) = ListaCon(930001, 930002, 930003);
            Elegir(lista, 930003);

            messenger.Send(new PedidoBorradoMensaje("1", 930003));

            CollectionAssert.AreEqual(new[] { 930001, 930002 }, Numeros(lista.ListaPedidos.Lista));
            Assert.AreEqual(930002, ((ResumenPedido)lista.ListaPedidos.ElementoSeleccionado).numero);
        }

        [TestMethod]
        public void LaLista_SiSeQuedaVacia_DejaElDetalleLimpio_SinAbrirElPedidoVacio()
        {
            var (lista, navegacion) = ListaCon(930001);
            Elegir(lista, 930001);
            Fake.ClearRecordedCalls(navegacion);

            messenger.Send(new PedidoBorradoMensaje("1", 930001));

            Assert.AreEqual(0, lista.ListaPedidos.Lista.Count);
            Assert.IsNull(lista.ListaPedidos.ElementoSeleccionado);
            A.CallTo(() => navegacion.QuitarVistas("DetallePedidoRegion")).MustHaveHappened();
            A.CallTo(() => navegacion.RequestNavigate(A<string>._, A<string>._, A<ParametrosNavegacion>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public void LaLista_RespetaElFiltro_EligeElSiguienteDeLoQueSeVe()
        {
            // 930001 y 930003 son del cliente 10001; 930002, del 10000: con el filtro «10001» se ven 930001 y 930003
            var (lista, _) = ListaCon(930001, 930002, 930003);
            lista.ListaPedidos.Filtro = "10001";
            CollectionAssert.AreEqual(new[] { 930001, 930003 }, Numeros(lista.ListaPedidos.Lista), "Preparación del filtro");
            Elegir(lista, 930001);

            messenger.Send(new PedidoBorradoMensaje("1", 930001));

            Assert.AreEqual(930003, ((ResumenPedido)lista.ListaPedidos.ElementoSeleccionado).numero, "No salta al 930002, que el filtro esconde");
            CollectionAssert.AreEqual(new[] { 930003 }, Numeros(lista.ListaPedidos.Lista));
            CollectionAssert.AreEqual(new[] { 930002, 930003 }, Numeros(lista.ListaPedidos.ListaOriginal));
        }

        [TestMethod]
        public void LaLista_SiElBorradoNoEraElElegido_NoCambiaLaSeleccion()
        {
            var (lista, _) = ListaCon(930001, 930002, 930003);
            Elegir(lista, 930003);

            messenger.Send(new PedidoBorradoMensaje("1", 930001));

            Assert.AreEqual(930003, ((ResumenPedido)lista.ListaPedidos.ElementoSeleccionado).numero);
            CollectionAssert.AreEqual(new[] { 930002, 930003 }, Numeros(lista.ListaPedidos.Lista));
        }

        [TestMethod]
        public void PedidoAElegirTrasBorrar_Pura()
        {
            var a = new ResumenPedido { empresa = "1", numero = 1 };
            var b = new ResumenPedido { empresa = "1", numero = 2 };
            Func<IFiltrableItem, bool> esA = i => i == a;
            Assert.AreSame(b, ListaPedidosVentaViewModel.PedidoAElegirTrasBorrar(new ObservableCollection<IFiltrableItem> { a, b }, esA));
            Assert.AreSame(b, ListaPedidosVentaViewModel.PedidoAElegirTrasBorrar(new ObservableCollection<IFiltrableItem> { b, a }, esA));
            Assert.IsNull(ListaPedidosVentaViewModel.PedidoAElegirTrasBorrar(new ObservableCollection<IFiltrableItem> { a }, esA));
            Assert.IsNull(ListaPedidosVentaViewModel.PedidoAElegirTrasBorrar(new ObservableCollection<IFiltrableItem> { b }, esA), "No estaba en lo que se ve");
            Assert.IsNull(ListaPedidosVentaViewModel.PedidoAElegirTrasBorrar(null, esA));
        }
    }
}

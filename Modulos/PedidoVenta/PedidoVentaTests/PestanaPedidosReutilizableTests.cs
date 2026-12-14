using CommunityToolkit.Mvvm.Messaging;
using ControlesUsuario.Dialogs;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Models;
using Nesto.Modulos.PedidoVenta;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using static Nesto.Modulos.PedidoVenta.PedidoVentaModel;

namespace PedidoVentaTests
{
    /// <summary>
    /// Sugerencia 1677 (OK de Carlos 14/12/26): al grabar un pedido NUEVO en la plantilla se abría siempre otra pestaña «Pedidos» y la
    /// que ya había se quedaba con la lista vieja. Ahora se reutiliza la pestaña «Pedidos» abierta que no tenga nada sin guardar (la
    /// activada más recientemente), se pone al día su lista y se elige el pedido; si todas tienen algo sin guardar, no se sabe o no hay
    /// ninguna, una pestaña nueva como antes.
    /// </summary>
    [TestClass]
    public class PestanaPedidosReutilizableTests
    {
        private const EstadoCambiosPestanaPedidos SIN = EstadoCambiosPestanaPedidos.SinCambios;
        private const EstadoCambiosPestanaPedidos CON = EstadoCambiosPestanaPedidos.ConCambios;
        private const EstadoCambiosPestanaPedidos NO_SE_SABE = EstadoCambiosPestanaPedidos.NoSeSabe;

        private static List<PestanaPedidosCandidata> Candidatas(params (long orden, EstadoCambiosPestanaPedidos estado)[] pestanas)
            => pestanas.Select(p => new PestanaPedidosCandidata(p.orden, p.estado)).ToList();

        #region La regla: qué pestaña se reutiliza

        [TestMethod]
        public void Elegir_SinPestanas_Ninguna()
        {
            Assert.AreEqual(-1, ReglaPestanaPedidosReutilizable.Elegir(Candidatas()));
            Assert.AreEqual(-1, ReglaPestanaPedidosReutilizable.Elegir(null));
        }

        [TestMethod]
        public void Elegir_UnaSinCambios_Esa()
        {
            Assert.AreEqual(0, ReglaPestanaPedidosReutilizable.Elegir(Candidatas((3, SIN))));
        }

        [TestMethod]
        public void Elegir_ConCambiosONoSeSabe_Ninguna()
        {
            Assert.AreEqual(-1, ReglaPestanaPedidosReutilizable.Elegir(Candidatas((3, CON))));
            Assert.AreEqual(-1, ReglaPestanaPedidosReutilizable.Elegir(Candidatas((3, NO_SE_SABE))));
            Assert.AreEqual(-1, ReglaPestanaPedidosReutilizable.Elegir(Candidatas((3, CON), (5, NO_SE_SABE))));
        }

        [TestMethod]
        public void Elegir_Varias_LaActivadaMasRecientementeDeLasQueNoTienenCambios()
        {
            Assert.AreEqual(1, ReglaPestanaPedidosReutilizable.Elegir(Candidatas((3, SIN), (7, SIN), (5, SIN))));
            Assert.AreEqual(2, ReglaPestanaPedidosReutilizable.Elegir(Candidatas((3, SIN), (9, CON), (5, SIN))),
                "La más reciente tiene cambios: no se toca, se usa la siguiente que no los tiene");
        }

        [TestMethod]
        public void Elegir_SiNoSeSabeCuandoSeActivaron_LaPrimeraSinCambios()
        {
            Assert.AreEqual(1, ReglaPestanaPedidosReutilizable.Elegir(Candidatas((0, CON), (0, SIN), (0, SIN))));
        }

        [TestMethod]
        public void EstadoDeLaPestana_SinListaOConLaListaOcupada_NoSeSabe()
        {
            Assert.AreEqual(NO_SE_SABE, ReglaPestanaPedidosReutilizable.EstadoDeLaPestana(false, false, false, new[] { SIN }));
            Assert.AreEqual(NO_SE_SABE, ReglaPestanaPedidosReutilizable.EstadoDeLaPestana(true, true, false, new EstadoCambiosPestanaPedidos[0]));
        }

        [TestMethod]
        public void EstadoDeLaPestana_SinDetalle_SinCambiosSoloSiNoHayPedidoElegido()
        {
            Assert.AreEqual(SIN, ReglaPestanaPedidosReutilizable.EstadoDeLaPestana(true, false, false, null));
            Assert.AreEqual(NO_SE_SABE, ReglaPestanaPedidosReutilizable.EstadoDeLaPestana(true, false, true, new EstadoCambiosPestanaPedidos[0]));
        }

        [TestMethod]
        public void EstadoDeLaPestana_ElPeorDeSusDetalles()
        {
            Assert.AreEqual(SIN, ReglaPestanaPedidosReutilizable.EstadoDeLaPestana(true, false, true, new[] { SIN }));
            Assert.AreEqual(CON, ReglaPestanaPedidosReutilizable.EstadoDeLaPestana(true, false, true, new[] { SIN, NO_SE_SABE, CON }));
            Assert.AreEqual(NO_SE_SABE, ReglaPestanaPedidosReutilizable.EstadoDeLaPestana(true, false, true, new[] { SIN, NO_SE_SABE }));
        }

        #endregion

        #region La regla: lo que tiene sin guardar el detalle

        private static PedidoVentaDTO Pedido() => new PedidoVentaDTO
        {
            empresa = "1",
            numero = 930001,
            cliente = "15191",
            contacto = "0",
            Lineas = new List<LineaPedidoVentaDTO>
            {
                new LineaPedidoVentaDTO { id = 1, Producto = "38093", Cantidad = 2, almacen = "ALG", tipoLinea = 1, fechaEntrega = new DateTime(2026, 12, 15) }
            }
        };

        [TestMethod]
        public void EstadoDelDetalle_SinPedido_SinCambios()
        {
            Assert.AreEqual(SIN, ReglaPestanaPedidosReutilizable.EstadoDelDetalle(null, false, false, null));
        }

        [TestMethod]
        public void EstadoDelDetalle_IgualQueLaFoto_SinCambios()
        {
            PedidoVentaDTO foto = Pedido();
            Assert.AreEqual(SIN, ReglaPestanaPedidosReutilizable.EstadoDelDetalle(FusionCambiosPedido.ClonarPedido(foto), false, false, foto));
        }

        [TestMethod]
        public void EstadoDelDetalle_ConTieneCambiosSinGuardar_ConCambios()
        {
            PedidoVentaDTO foto = Pedido();
            Assert.AreEqual(CON, ReglaPestanaPedidosReutilizable.EstadoDelDetalle(FusionCambiosPedido.ClonarPedido(foto), false, true, foto));
        }

        [TestMethod]
        public void EstadoDelDetalle_UnaLineaCambiadaNuevaOBorrada_ConCambios()
        {
            // La foto del guardado (TieneCambiosSinGuardar) solo compara la cabecera: las líneas las mira la fusión de Nesto#642
            PedidoVentaDTO foto = Pedido();

            PedidoVentaDTO cantidad = FusionCambiosPedido.ClonarPedido(foto);
            cantidad.Lineas.First().Cantidad = 5;
            Assert.AreEqual(CON, ReglaPestanaPedidosReutilizable.EstadoDelDetalle(cantidad, false, false, foto));

            PedidoVentaDTO nueva = FusionCambiosPedido.ClonarPedido(foto);
            nueva.Lineas.Add(new LineaPedidoVentaDTO { id = 0, Producto = "17404", Cantidad = 1, tipoLinea = 1 });
            Assert.AreEqual(CON, ReglaPestanaPedidosReutilizable.EstadoDelDetalle(nueva, false, false, foto));

            PedidoVentaDTO borrada = FusionCambiosPedido.ClonarPedido(foto);
            borrada.Lineas.Clear();
            Assert.AreEqual(CON, ReglaPestanaPedidosReutilizable.EstadoDelDetalle(borrada, false, false, foto));
        }

        [TestMethod]
        public void EstadoDelDetalle_SinFotoOGuardando_NoSeSabe()
        {
            PedidoVentaDTO foto = Pedido();
            Assert.AreEqual(NO_SE_SABE, ReglaPestanaPedidosReutilizable.EstadoDelDetalle(foto, false, false, null));
            Assert.AreEqual(NO_SE_SABE, ReglaPestanaPedidosReutilizable.EstadoDelDetalle(FusionCambiosPedido.ClonarPedido(foto), true, false, foto));
        }

        #endregion

        #region El detalle de verdad

        private static DetallePedidoViewModel Detalle()
            => new DetallePedidoViewModel(A.Fake<IServicioNavegacion>(), A.Fake<IConfiguracion>(), A.Fake<IPedidoVentaService>(), new WeakReferenceMessenger(),
                A.Fake<IServicioDialogos>(), A.Fake<IAbridorPedidos>(), A.Fake<IServicioAutenticacion>());

        private static DetallePedidoViewModel DetalleGuardado()
        {
            DetallePedidoViewModel detalle = Detalle();
            detalle.pedido = new PedidoVentaWrapper(Pedido());
            detalle.MarcarComoGuardado();
            return detalle;
        }

        [TestMethod]
        public void Detalle_RecienGuardado_SinCambios_YAlCambiarUnaLineaOLaCabecera_ConCambios()
        {
            DetallePedidoViewModel detalle = DetalleGuardado();
            Assert.AreEqual(SIN, detalle.EstadoCambiosPestana);

            detalle.pedido.Model.Lineas.First().Cantidad = 7;
            Assert.AreEqual(CON, detalle.EstadoCambiosPestana);

            DetallePedidoViewModel otro = DetalleGuardado();
            otro.pedido.Model.comentarios = "llamar antes";
            Assert.AreEqual(CON, otro.EstadoCambiosPestana);
        }

        [TestMethod]
        public void Detalle_PedidoNuevoSinGuardar_ConCambios()
        {
            DetallePedidoViewModel detalle = Detalle();
            detalle.pedido = new PedidoVentaWrapper(new PedidoVentaDTO { empresa = "1", numero = 0, Lineas = new List<LineaPedidoVentaDTO>() });
            Assert.AreEqual(CON, detalle.EstadoCambiosPestana);
        }

        #endregion

        #region El camino: reutiliza, abre nueva con cambios pendientes, sin pestaña

        private sealed class Pestana
        {
            public PedidoVentaViewModel ViewModel { get; set; }
            public ListaPedidosVentaViewModel Lista { get; set; }
            public IPedidoVentaService ServicioLista { get; set; }
        }

        private static Pestana CrearPestana(DetallePedidoViewModel detalle = null, bool conPedidoElegido = false)
        {
            IPedidoVentaService servicio = A.Fake<IPedidoVentaService>();
            A.CallTo(() => servicio.cargarListaPedidos(A<string>._, A<bool>._, A<bool>._, A<bool>._)).Returns(new ObservableCollection<ResumenPedido>
            {
                new ResumenPedido { empresa = "1  ", numero = 930050, cliente = "15191", nombre = "EL EDÉN" },
                new ResumenPedido { empresa = "1  ", numero = 930001, cliente = "10001", nombre = "PELUQUERÍA LOLA" }
            });
            IServicioNavegacion ambito = A.Fake<IServicioNavegacion>();
            var lista = new ListaPedidosVentaViewModel(A.Fake<IConfiguracion>(), servicio, new WeakReferenceMessenger(), A.Fake<IServicioDialogos>(),
                A.Fake<IServicioNavegacion>())
            {
                NavegacionAmbito = ambito
            };
            lista.ListaPedidos.ListaOriginal = new ObservableCollection<IFiltrableItem>
            {
                new ResumenPedido { empresa = "1  ", numero = 930001, cliente = "10001", nombre = "PELUQUERÍA LOLA" }
            };
            // Con un solo pedido la lista lo elige sola: se deja como pide cada prueba
            lista.ListaPedidos.ElementoSeleccionado = conPedidoElegido ? lista.ListaPedidos.ListaOriginal[0] : null;
            Fake.ClearRecordedCalls(servicio);
            A.CallTo(() => ambito.ViewModelsDeLaRegion("ListaPedidosRegion")).Returns(new List<object> { lista });
            A.CallTo(() => ambito.ViewModelsDeLaRegion("DetallePedidoRegion"))
                .Returns(detalle == null ? new List<object>() : new List<object> { detalle });
            var vm = new PedidoVentaViewModel(A.Fake<IServicioNavegacion>(), A.Fake<IConfiguracion>(), A.Fake<IPedidoVentaService>(), A.Fake<IResolutorNesto>())
            {
                NavegacionAmbito = ambito
            };
            return new Pestana { ViewModel = vm, Lista = lista, ServicioLista = servicio };
        }

        private static IServicioNavegacion ShellCon(params Pestana[] pestanas)
        {
            IServicioNavegacion shell = A.Fake<IServicioNavegacion>();
            var abiertas = new List<object> { new object() }; // otra pestaña cualquiera (p. ej. Clientes)
            abiertas.AddRange(pestanas.Select(p => p.ViewModel));
            A.CallTo(() => shell.ViewModelsDeLaRegion("MainRegion")).Returns(abiertas);
            A.CallTo(() => shell.ActivarVista("MainRegion", A<object>._)).Returns(true);
            return shell;
        }

        [TestMethod]
        public async Task SinCambiosPendientes_SeReutiliza_SeActiva_LaListaSeReleeYQuedaElegidoElPedidoNuevo()
        {
            Pestana pestana = CrearPestana(DetalleGuardado(), conPedidoElegido: true);
            IServicioNavegacion shell = ShellCon(pestana);

            Task carga = PedidoVentaViewModel.MostrarEnPestanaAbierta(shell, "1", 930050);

            Assert.IsNotNull(carga, "Se reutiliza: no hay que abrir otra pestaña");
            await carga;
            A.CallTo(() => shell.ActivarVista("MainRegion", pestana.ViewModel)).MustHaveHappenedOnceExactly();
            A.CallTo(() => pestana.ServicioLista.cargarListaPedidos(A<string>._, A<bool>._, A<bool>._, A<bool>._)).MustHaveHappenedOnceExactly();
            var elegido = (ResumenPedido)pestana.Lista.ListaPedidos.ElementoSeleccionado;
            Assert.AreEqual(930050, elegido.numero);
            Assert.AreEqual("EL EDÉN", elegido.nombre, "Es el resumen de la lista releída, no uno a medias");
            Assert.IsTrue(pestana.Lista.ListaPedidos.Lista.Contains(elegido), "El pedido nuevo aparece en la lista");
        }

        [TestMethod]
        public async Task SinPedidoElegido_TambienSeReutiliza()
        {
            Pestana pestana = CrearPestana();
            IServicioNavegacion shell = ShellCon(pestana);

            Task carga = PedidoVentaViewModel.MostrarEnPestanaAbierta(shell, "1", 930050);

            Assert.IsNotNull(carga);
            await carga;
            Assert.AreEqual(930050, ((ResumenPedido)pestana.Lista.ListaPedidos.ElementoSeleccionado).numero);
        }

        [TestMethod]
        public async Task ConFiltroPuesto_SeQuitaParaQueSeVeaElPedidoNuevo()
        {
            Pestana pestana = CrearPestana();
            pestana.Lista.ListaPedidos.Filtro = "lola";
            IServicioNavegacion shell = ShellCon(pestana);

            await PedidoVentaViewModel.MostrarEnPestanaAbierta(shell, "1", 930050);

            Assert.IsTrue(string.IsNullOrEmpty(pestana.Lista.ListaPedidos.Filtro));
            Assert.AreEqual(2, pestana.Lista.ListaPedidos.Lista.Count);
        }

        [TestMethod]
        public async Task SiLaApiAunNoLoDaEnLaLista_SeEligeIgual()
        {
            Pestana pestana = CrearPestana();
            IServicioNavegacion shell = ShellCon(pestana);

            await PedidoVentaViewModel.MostrarEnPestanaAbierta(shell, "1", 930099);

            var elegido = (ResumenPedido)pestana.Lista.ListaPedidos.ElementoSeleccionado;
            Assert.AreEqual(930099, elegido.numero);
            Assert.AreSame(elegido, pestana.Lista.ListaPedidos.ListaOriginal[0], "Arriba de la lista");
        }

        [TestMethod]
        public void ConCambiosSinGuardar_NoSeToca_YSeAbrePestanaNueva()
        {
            DetallePedidoViewModel detalle = DetalleGuardado();
            detalle.pedido.Model.Lineas.First().Cantidad = 9; // a medias, sin guardar
            Pestana pestana = CrearPestana(detalle, conPedidoElegido: true);
            IServicioNavegacion shell = ShellCon(pestana);

            Task carga = PedidoVentaViewModel.MostrarEnPestanaAbierta(shell, "1", 930050);

            Assert.IsNull(carga, "Pestaña nueva, como antes");
            A.CallTo(() => shell.ActivarVista(A<string>._, A<object>._)).MustNotHaveHappened();
            A.CallTo(() => pestana.ServicioLista.cargarListaPedidos(A<string>._, A<bool>._, A<bool>._, A<bool>._)).MustNotHaveHappened();
            Assert.AreEqual(930001, ((ResumenPedido)pestana.Lista.ListaPedidos.ElementoSeleccionado).numero);
            Assert.AreEqual(9, detalle.pedido.Model.Lineas.First().Cantidad);
        }

        [TestMethod]
        public void PedidoElegidoSinDetalleALaVista_NoSeSabe_YSeAbrePestanaNueva()
        {
            Pestana pestana = CrearPestana(detalle: null, conPedidoElegido: true);

            Assert.IsNull(PedidoVentaViewModel.MostrarEnPestanaAbierta(ShellCon(pestana), "1", 930050));
        }

        [TestMethod]
        public void SinPestanaPedidos_SeAbrePestanaNueva()
        {
            Assert.IsNull(PedidoVentaViewModel.MostrarEnPestanaAbierta(ShellCon(), "1", 930050));
            Assert.IsNull(PedidoVentaViewModel.MostrarEnPestanaAbierta(null, "1", 930050));
        }

        [TestMethod]
        public void SiNoSePuedeActivar_SeAbrePestanaNueva()
        {
            Pestana pestana = CrearPestana();
            IServicioNavegacion shell = ShellCon(pestana);
            A.CallTo(() => shell.ActivarVista("MainRegion", A<object>._)).Returns(false);

            Assert.IsNull(PedidoVentaViewModel.MostrarEnPestanaAbierta(shell, "1", 930050));
            A.CallTo(() => pestana.ServicioLista.cargarListaPedidos(A<string>._, A<bool>._, A<bool>._, A<bool>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Varias_SeReutilizaLaActivadaMasRecientemente_YLasDemasNoSeTocan()
        {
            Pestana antigua = CrearPestana();
            Pestana reciente = CrearPestana();
            Pestana conCambios = CrearPestana(Detalle()); // un pedido nuevo a medias
            conCambios.Lista.ListaPedidos.ElementoSeleccionado = conCambios.Lista.ListaPedidos.ListaOriginal[0];
            ((DetallePedidoViewModel)conCambios.ViewModel.NavegacionAmbito.ViewModelsDeLaRegion("DetallePedidoRegion")[0]).pedido =
                new PedidoVentaWrapper(new PedidoVentaDTO { empresa = "1", numero = 0, Lineas = new List<LineaPedidoVentaDTO>() });
            antigua.ViewModel.IsActive = true;
            antigua.ViewModel.IsActive = false;
            reciente.ViewModel.IsActive = true;
            reciente.ViewModel.IsActive = false;
            conCambios.ViewModel.IsActive = true; // la última usada, pero tiene algo sin guardar
            conCambios.ViewModel.IsActive = false;
            IServicioNavegacion shell = ShellCon(antigua, reciente, conCambios);

            await PedidoVentaViewModel.MostrarEnPestanaAbierta(shell, "1", 930050);

            A.CallTo(() => shell.ActivarVista("MainRegion", reciente.ViewModel)).MustHaveHappenedOnceExactly();
            A.CallTo(() => shell.ActivarVista("MainRegion", A<object>.That.Not.IsSameAs(reciente.ViewModel))).MustNotHaveHappened();
            Assert.AreEqual(930050, ((ResumenPedido)reciente.Lista.ListaPedidos.ElementoSeleccionado).numero);
            Assert.IsNull(antigua.Lista.ListaPedidos.ElementoSeleccionado);
            A.CallTo(() => shell.CerrarVista(A<string>._, A<object>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public void CargarPedidoRecienGrabado_ConPestanaReutilizable_NoCreaOtraVista()
        {
            Pestana pestana = CrearPestana();
            IServicioNavegacion shell = ShellCon(pestana);
            IResolutorNesto resolutor = A.Fake<IResolutorNesto>();
            A.CallTo(() => resolutor.Resolver<IServicioNavegacion>()).Returns(shell);

            PedidoVentaViewModel.CargarPedidoRecienGrabado("1", 930050, resolutor);

            A.CallTo(() => resolutor.Resolver<PedidoVentaView>()).MustNotHaveHappened();
            A.CallTo(() => shell.AbrirVistaConAmbito(A<string>._, A<object>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public void CargarPedidoRecienGrabado_SinPestanaReutilizable_CreaLaVistaComoAntes()
        {
            IServicioNavegacion shell = ShellCon();
            IResolutorNesto resolutor = A.Fake<IResolutorNesto>();
            A.CallTo(() => resolutor.Resolver<IServicioNavegacion>()).Returns(shell);
            A.CallTo(() => resolutor.Resolver<PedidoVentaView>()).Returns(null);

            PedidoVentaViewModel.CargarPedidoRecienGrabado("1", 930050, resolutor);

            A.CallTo(() => resolutor.Resolver<PedidoVentaView>()).MustHaveHappenedOnceExactly();
        }

        #region Segunda parte (14/12/26): modificar o ampliar con la plantilla

        private static object ResumenNavegado(IServicioNavegacion ambito)
            => Fake.GetCalls(ambito)
                .Where(c => c.Method.Name == nameof(IServicioNavegacion.RequestNavigate) && c.Arguments.Count == 3
                    && (string)c.Arguments[0] == "DetallePedidoRegion")
                .Select(c => ((ParametrosNavegacion)c.Arguments[2]).GetValue<object>("resumenPedidoParameter"))
                .LastOrDefault();

        /// <summary>
        /// El caso habitual: la pestaña «Pedidos» enseñaba ESE pedido, se pulsó «Modificar con plantilla» y se ha guardado. Su detalle
        /// tiene la copia de antes (y quizá ya la banda de «el pedido ha cambiado», que no es nada sin guardar): se reutiliza, se elige
        /// el resumen de la lista releída y se vuelve a abrir el detalle, que lee el pedido de la API. La copia vieja no se queda.
        /// </summary>
        [TestMethod]
        public async Task ModificadoConPlantilla_LaPestanaQueLoEnsenaba_SeReutilizaYSeVuelveAAbrirSuDetalle()
        {
            DetallePedidoViewModel detalle = DetalleGuardado(); // el 930001 tal como estaba antes de modificarlo
            detalle.pedido.Model.Version = "v1";
            detalle.ProcesarPedidoCambiado(new PedidoCambiadoAviso { Empresa = "1", Pedido = 930001, Version = "v2", Usuario = "Carlos" });
            Assert.IsTrue(detalle.PedidoCambiadoPorOtro, "la banda del propio guardado de la plantilla");
            Assert.AreEqual(SIN, detalle.EstadoCambiosPestana, "la banda no es nada sin guardar");
            Pestana pestana = CrearPestana(detalle, conPedidoElegido: true);
            var antes = (ResumenPedido)pestana.Lista.ListaPedidos.ElementoSeleccionado;
            IServicioNavegacion shell = ShellCon(pestana);

            Task carga = PedidoVentaViewModel.MostrarEnPestanaAbierta(shell, "1", 930001);

            Assert.IsNotNull(carga, "se reutiliza la pestaña, no se abre otra");
            await carga;
            var despues = (ResumenPedido)pestana.Lista.ListaPedidos.ElementoSeleccionado;
            Assert.AreEqual(930001, despues.numero);
            Assert.AreNotSame(antes, despues, "es el resumen de la lista releída");
            IServicioNavegacion ambito = pestana.ViewModel.NavegacionAmbito;
            A.CallTo(() => ambito.QuitarVistas("DetallePedidoRegion")).MustHaveHappened();
            Assert.AreSame(despues, ResumenNavegado(ambito), "el detalle se vuelve a abrir con el pedido y lo lee de la API");
        }

        /// <summary>
        /// Si la lista no se puede releer, el pedido modificado sigue siendo el mismo objeto elegido: elegirlo otra vez no hace nada, así
        /// que se vuelve a abrir su detalle a propósito (si no, se quedaba la copia vieja y el siguiente guardado daba el 409).
        /// </summary>
        [TestMethod]
        public async Task ModificadoConPlantilla_SinPoderReleerLaLista_ElDetalleSeVuelveAAbrirIgual()
        {
            Pestana pestana = CrearPestana(DetalleGuardado(), conPedidoElegido: true);
            A.CallTo(() => pestana.ServicioLista.cargarListaPedidos(A<string>._, A<bool>._, A<bool>._, A<bool>._))
                .Throws(new Exception("sin red"));
            var elegido = (ResumenPedido)pestana.Lista.ListaPedidos.ElementoSeleccionado;
            IServicioNavegacion ambito = pestana.ViewModel.NavegacionAmbito;
            Fake.ClearRecordedCalls(ambito);

            await PedidoVentaViewModel.MostrarEnPestanaAbierta(ShellCon(pestana), "1", 930001);

            Assert.AreSame(elegido, pestana.Lista.ListaPedidos.ElementoSeleccionado);
            A.CallTo(() => ambito.QuitarVistas("DetallePedidoRegion")).MustHaveHappened();
            Assert.AreSame(elegido, ResumenNavegado(ambito));
        }

        [TestMethod]
        public void ModificadoConPlantilla_LaPestanaConCambiosSinGuardar_NoSeToca()
        {
            DetallePedidoViewModel detalle = DetalleGuardado();
            detalle.pedido.Model.comentarios = "a medias";
            Pestana pestana = CrearPestana(detalle, conPedidoElegido: true);

            Assert.IsNull(PedidoVentaViewModel.MostrarEnPestanaAbierta(ShellCon(pestana), "1", 930001), "pestaña nueva, como antes");
            Assert.AreEqual("a medias", detalle.pedido.Model.comentarios);
        }

        #endregion

        [TestMethod]
        public void IsActive_ApuntaElOrdenDeActivacion()
        {
            var primera = CrearPestana().ViewModel;
            var segunda = CrearPestana().ViewModel;
            Assert.AreEqual(0, primera.OrdenActivacion, "Nunca activada");

            primera.IsActive = true;
            segunda.IsActive = true;

            Assert.IsTrue(segunda.OrdenActivacion > primera.OrdenActivacion);
        }

        #endregion
    }
}

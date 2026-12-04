using CommunityToolkit.Mvvm.Messaging;
using ControlesUsuario.Dialogs;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Models;
using Nesto.Modulos.PedidoVenta;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace PedidoVentaTests
{
    /// <summary>
    /// Nesto#658 (pedido 931867, Carlos 30/11/26): al guardar, Nesto dijo primero que el pedido lo había modificado Javier (que lo
    /// tocó el 27/11) y luego que «usted mismo». La causa: un «Crear factura» que la API rechaza ya ha escrito en el pedido (visto
    /// bueno y recálculo de las líneas) sin cambiar quién ni cuándo, así que la versión cambia y la API atribuye el cambio al último
    /// que tocó el pedido con nombre. Ahora, tras un intento de facturar que falla, el detalle se pone al día solo si no ha cambiado
    /// nada de lo que edita el usuario; y si aun así llega el 409, no se atribuye a quien ya estaba en la versión de la pantalla.
    /// </summary>
    [TestClass]
    public class PedidoCambiadoSinAutorTests
    {
        private const int NUMERO = 931867;
        private const string HUELLA = "h1";
        private static readonly DateTime HOY = new DateTime(2026, 11, 30);
        private static readonly DateTime JAVIER = new DateTime(2026, 11, 27, 12, 56, 0);
        private static readonly DateTime AL_ABRIRLO = new DateTime(2026, 11, 30, 17, 20, 0);

        private const string MENSAJE_409_JAVIER = "El pedido 931867 lo ha modificado Javier el 27/11/2026 a las 12:56 desde que usted lo abrió. Recárguelo y vuelva a hacer los cambios.";

        private static PedidoVentaDTO Pedido(string version) => new PedidoVentaDTO
        {
            empresa = "1",
            numero = NUMERO,
            cliente = "8518",
            contacto = "2",
            Version = version,
            Lineas = new List<LineaPedidoVentaDTO>
            {
                new LineaPedidoVentaDTO { id = 1, Producto = "22624", Cantidad = 3, almacen = "ALG", tipoLinea = 1, estado = 2, Albaran = 734471, fechaEntrega = new DateTime(2026, 11, 27) },
                new LineaPedidoVentaDTO { id = 2, Producto = "38552", Cantidad = 2, almacen = "ALG", tipoLinea = 1, estado = -1, fechaEntrega = new DateTime(2026, 11, 27) }
            }
        };

        private static VersionPedidoModel Version(string version, string huella, string usuario = "Javier", DateTime? fecha = null) =>
            new VersionPedidoModel { Version = version, HuellaContenido = huella, Usuario = usuario, Fecha = fecha ?? JAVIER, Pickings = new List<int>() };

        /// <summary>El detalle con el pedido cargado del servidor a las 17:20 (y su huella leída).</summary>
        private static async Task<DetallePedidoViewModel> VmCargado(IPedidoVentaService servicio, IServicioDialogos dialogos)
        {
            IConfiguracion configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.usuario).Returns(@"NUEVAVISION\Carlos");
            var vm = new DetallePedidoViewModel(A.Fake<IServicioNavegacion>(), configuracion, servicio, new WeakReferenceMessenger(),
                dialogos, A.Fake<IAbridorPedidos>(), A.Fake<IServicioAutenticacion>());
            vm.Ahora = () => AL_ABRIRLO;
            vm.Hoy = () => HOY;
            await vm.CargarPedidoAsync(new PedidoVentaModel.ResumenPedido { empresa = "1", numero = NUMERO });
            await vm.RecordarHuellaEnCurso;
            return vm;
        }

        private static List<string> DialogoContesta(IServicioDialogos dialogos, ResultadoBoton respuesta)
        {
            var mensajes = new List<string>();
            A.CallTo(() => dialogos.ShowDialog(ServicioDialogosBase.ConfirmationDialog, A<ParametrosDialogo>._, A<Action<ResultadoDialogo>>._))
                .Invokes((string nombre, ParametrosDialogo parametros, Action<ResultadoDialogo> callback) =>
                {
                    mensajes.Add(parametros.GetValue<string>("message"));
                    callback?.Invoke(new ResultadoDialogo(respuesta));
                });
            return mensajes;
        }

        #region Textos (puros)

        [TestMethod]
        public void AutoriaAnterior_SoloSiEsAnteriorConMargen()
        {
            Assert.IsTrue(DetallePedidoViewModel.AutoriaAnteriorALaVersion(JAVIER, AL_ABRIRLO));
            Assert.IsFalse(DetallePedidoViewModel.AutoriaAnteriorALaVersion(AL_ABRIRLO.AddSeconds(-10), AL_ABRIRLO), "Dentro del margen del reloj");
            Assert.IsFalse(DetallePedidoViewModel.AutoriaAnteriorALaVersion(AL_ABRIRLO.AddMinutes(3), AL_ABRIRLO), "Después: es de verdad");
            Assert.IsFalse(DetallePedidoViewModel.AutoriaAnteriorALaVersion(null, AL_ABRIRLO));
            Assert.IsFalse(DetallePedidoViewModel.AutoriaAnteriorALaVersion(JAVIER, null), "Sin saber desde cuándo, como antes");
        }

        [TestMethod]
        public void GuardadoPropio_MismoUsuarioSinDominioYDentroDelGuardado()
        {
            DateTime desde = HOY.AddHours(17).AddMinutes(29);
            DateTime hasta = desde.AddSeconds(2);
            Assert.IsTrue(DetallePedidoViewModel.EsElGuardadoPropio("Carlos", desde.AddSeconds(1), @"NUEVAVISION\Carlos", desde, hasta));
            Assert.IsFalse(DetallePedidoViewModel.EsElGuardadoPropio("Aida", desde.AddSeconds(1), @"NUEVAVISION\Carlos", desde, hasta), "Otra persona");
            Assert.IsFalse(DetallePedidoViewModel.EsElGuardadoPropio("Carlos", desde.AddMinutes(5), @"NUEVAVISION\Carlos", desde, hasta), "Otro guardado suyo, después");
            Assert.IsFalse(DetallePedidoViewModel.EsElGuardadoPropio("Carlos", desde, @"NUEVAVISION\Carlos", null, null), "Sin guardado propio");
        }

        [TestMethod]
        public void TextoBanda_ConAutoriaAnterior_NoSeLaAtribuye()
        {
            string texto = DetallePedidoViewModel.TextoBandaConAutoria("h1", new List<int>(), "Javier", JAVIER, "h2", new List<int>(), null, HOY, true);

            // Carlos 04/12/26: sin el nombre (antes «(Javier, el 27/11/2026 a las 12:56)»): un nombre en la banda se lee como «ha sido él»
            Assert.AreEqual("Este pedido ha cambiado en el servidor, pero no consta quién: el último cambio con nombre " +
                "ya lo tenía usted. Puede ser un proceso automático, como un intento de facturar que no ha salido. Recárguelo antes de guardar.", texto);
        }

        [TestMethod]
        public void TextoBanda_ConAutoriaAnteriorYMismaHuella_DiceQueNoHaCambiadoLoSuyo()
        {
            string texto = DetallePedidoViewModel.TextoBandaConAutoria("h1", new List<int>(), "Carlos", HOY.AddHours(17).AddMinutes(10), "h1", new List<int>(), null, HOY, true);

            StringAssert.Contains(texto, "no consta quién: el último cambio con nombre ya lo tenía usted");
            Assert.IsFalse(texto.Contains("Carlos"), texto);
            StringAssert.Contains(texto, "No ha cambiado nada de lo que usted edita");
        }

        [TestMethod]
        public void TextoBanda_ConAutoriaAnteriorYPickingSacado_ElPickingSinNombre()
        {
            string texto = DetallePedidoViewModel.TextoBandaConAutoria("h1", new List<int>(), "Javier", JAVIER, "h1", new List<int> { 100123 }, null, HOY, true);

            Assert.AreEqual("Almacén ha sacado el picking 100123 de este pedido. Recárguelo antes de guardar.", texto);
        }

        [TestMethod]
        public void TextoBanda_CambioPosteriorACuandoSeAbrio_ElDeSiempre()
        {
            string texto = DetallePedidoViewModel.TextoBandaConAutoria("h1", new List<int>(), "Aida", AL_ABRIRLO.AddMinutes(5), "h2", new List<int>(), null, HOY, false);

            Assert.AreEqual("Aida ha modificado este pedido a las 17:25. Recárguelo antes de guardar.", texto);
        }

        #endregion

        #region El 409 al guardar

        [TestMethod]
        public async Task Guardar_409DeUnCambioQueYaTenia_NoDiceQueLoHaModificadoJavier()
        {
            IPedidoVentaService servicio = A.Fake<IPedidoVentaService>();
            A.CallTo(() => servicio.cargarPedido("1", NUMERO)).Returns(Pedido("v1"));
            A.CallTo(() => servicio.LeerVersionPedido("1", NUMERO)).Returns(Version("v1", HUELLA));
            A.CallTo(() => servicio.modificarPedido(A<PedidoVentaDTO>._))
                .ThrowsAsync(new PedidoCambiadoException(MENSAJE_409_JAVIER, "Javier", JAVIER, new List<int>(), HUELLA));
            IServicioDialogos dialogos = A.Fake<IServicioDialogos>();
            List<string> mensajes = DialogoContesta(dialogos, ResultadoBoton.Cancel);
            DetallePedidoViewModel vm = await VmCargado(servicio, dialogos);

            await vm.ModificarPedidoAsync();

            string mensaje = mensajes.Single();
            Assert.IsFalse(mensaje.Contains("lo ha modificado Javier"), mensaje);
            StringAssert.Contains(mensaje, "no consta quién");
            StringAssert.Contains(mensaje, "No ha cambiado nada de lo que usted edita");
            Assert.IsTrue(vm.PedidoCambiadoPorOtro, "No se ha guardado: sigue la banda");
            Assert.IsFalse(vm.TextoPedidoCambiadoPorOtro.StartsWith("Javier"), vm.TextoPedidoCambiadoPorOtro);
        }

        [TestMethod]
        public async Task Guardar_409DeUnCambioPosterior_ElMensajeDeLaApi()
        {
            const string AIDA = "El pedido 931867 lo ha modificado Aida a las 17:25 desde que usted lo abrió. Recárguelo y vuelva a hacer los cambios.";
            IPedidoVentaService servicio = A.Fake<IPedidoVentaService>();
            A.CallTo(() => servicio.cargarPedido("1", NUMERO)).Returns(Pedido("v1"));
            A.CallTo(() => servicio.LeerVersionPedido("1", NUMERO)).Returns(Version("v1", HUELLA));
            A.CallTo(() => servicio.modificarPedido(A<PedidoVentaDTO>._))
                .ThrowsAsync(new PedidoCambiadoException(AIDA, "Aida", AL_ABRIRLO.AddMinutes(5), new List<int>(), "h2"));
            IServicioDialogos dialogos = A.Fake<IServicioDialogos>();
            List<string> mensajes = DialogoContesta(dialogos, ResultadoBoton.Cancel);
            DetallePedidoViewModel vm = await VmCargado(servicio, dialogos);

            await vm.ModificarPedidoAsync();

            StringAssert.Contains(mensajes.Single(), AIDA);
            Assert.AreEqual("Aida ha modificado este pedido a las 17:25. Recárguelo antes de guardar.", vm.TextoPedidoCambiadoPorOtro);
        }

        [TestMethod]
        public async Task Guardar_TrasUnGuardadoPropio_SuPropioCambioYaNoSeLeAtribuye()
        {
            // El segundo caso: guarda a las 17:29 (la API devuelve la versión nueva) y, más tarde, el 409 lo atribuye a él mismo a esa hora
            IPedidoVentaService servicio = A.Fake<IPedidoVentaService>();
            A.CallTo(() => servicio.cargarPedido("1", NUMERO)).Returns(Pedido("v1"));
            DateTime guardado = HOY.AddHours(17).AddMinutes(29);
            A.CallTo(() => servicio.LeerVersionPedido("1", NUMERO)).ReturnsNextFromSequence(
                Version("v1", HUELLA), Version("v2", HUELLA, "Carlos", guardado), Version("v2", HUELLA, "Carlos", guardado));
            int llamadas = 0;
            A.CallTo(() => servicio.modificarPedido(A<PedidoVentaDTO>._)).ReturnsLazily((PedidoVentaDTO p) =>
            {
                if (++llamadas == 1)
                {
                    p.Version = "v2";
                    return Task.FromResult(new List<AvisoPedidoModel>());
                }
                throw new PedidoCambiadoException("El pedido 931867 lo ha modificado usted mismo a las 17:29 (desde otra ventana o con otra acción) después de abrirlo. Recárguelo y vuelva a hacer los cambios.",
                    "Carlos", guardado, new List<int>(), HUELLA);
            });
            IServicioDialogos dialogos = A.Fake<IServicioDialogos>();
            List<string> mensajes = DialogoContesta(dialogos, ResultadoBoton.Cancel);
            DetallePedidoViewModel vm = await VmCargado(servicio, dialogos);
            vm.Ahora = () => guardado.AddSeconds(2);
            await vm.ModificarPedidoAsync();
            Assert.AreEqual(guardado.AddSeconds(2), vm.VersionConocidaDesde, "La versión del PUT incluye lo guardado hasta entonces");

            await vm.RecordarHuellaEnCurso;
            Assert.IsFalse(vm.PedidoCambiadoPorOtro);

            vm.Ahora = () => guardado.AddMinutes(3);
            await vm.ModificarPedidoAsync();

            A.CallTo(() => servicio.modificarPedido(A<PedidoVentaDTO>._)).MustHaveHappenedTwiceExactly();
            Assert.IsFalse(mensajes.Single().Contains("usted mismo"), mensajes.Single());
            StringAssert.Contains(mensajes.Single(), "no consta quién");
        }

        #endregion

        #region Tras un intento de facturar que falla

        private static IPedidoVentaService ServicioQueNoFactura(params VersionPedidoModel[] versiones)
        {
            IPedidoVentaService servicio = A.Fake<IPedidoVentaService>();
            A.CallTo(() => servicio.cargarPedido("1", NUMERO)).ReturnsNextFromSequence(Pedido("v1"), Pedido("v2"));
            A.CallTo(() => servicio.LeerVersionPedido("1", NUMERO)).ReturnsNextFromSequence(versiones);
            A.CallTo(() => servicio.CrearFacturaVenta("1", NUMERO, A<bool?>._))
                .ThrowsAsync(new Exception("El pedido se factura al completarlo y le quedan 2 líneas sin albarán."));
            return servicio;
        }

        private static IServicioDialogos DialogosQueConfirman()
        {
            IServicioDialogos dialogos = A.Fake<IServicioDialogos>();
            A.CallTo(() => dialogos.ShowConfirmationAnswer(A<string>._, A<string>._)).Returns(true);
            return dialogos;
        }

        [TestMethod]
        public async Task CrearFacturaQueFalla_SoloCambiaLoQueNoEdita_SeReleeYElSiguienteGuardarNoDa409()
        {
            // Carga (v1, h1) → tras el fallo la API ya ha tocado las líneas (v2, misma huella h1)
            IPedidoVentaService servicio = ServicioQueNoFactura(Version("v1", HUELLA), Version("v2", HUELLA), Version("v2", HUELLA));
            A.CallTo(() => servicio.modificarPedido(A<PedidoVentaDTO>._)).Returns(new List<AvisoPedidoModel>());
            IServicioDialogos dialogos = DialogosQueConfirman();
            DetallePedidoViewModel vm = await VmCargado(servicio, dialogos);

            await vm.CrearFacturaVentaAsync();

            A.CallTo(() => dialogos.ShowError(A<string>.That.Contains("al completarlo"))).MustHaveHappenedOnceExactly();
            A.CallTo(() => servicio.cargarPedido("1", NUMERO)).MustHaveHappenedTwiceExactly();
            Assert.AreEqual("v2", vm.pedido.Model.Version);
            Assert.IsFalse(vm.PedidoCambiadoPorOtro, "Sin banda: no ha cambiado nada suyo");
            await vm.ModificarPedidoAsync();
            A.CallTo(() => servicio.modificarPedido(A<PedidoVentaDTO>.That.Matches(p => p.Version == "v2"))).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task CrearFacturaQueFalla_ConLaMismaVersion_NoRelee()
        {
            IPedidoVentaService servicio = ServicioQueNoFactura(Version("v1", HUELLA), Version("v1", HUELLA));
            IServicioDialogos dialogos = DialogosQueConfirman();
            DetallePedidoViewModel vm = await VmCargado(servicio, dialogos);

            await vm.CrearFacturaVentaAsync();

            A.CallTo(() => servicio.cargarPedido("1", NUMERO)).MustHaveHappenedOnceExactly();
            Assert.IsFalse(vm.PedidoCambiadoPorOtro);
        }

        [TestMethod]
        public async Task CrearFacturaQueFalla_YOtroHaCambiadoElContenido_LaBandaSinReleer()
        {
            IPedidoVentaService servicio = ServicioQueNoFactura(Version("v1", HUELLA), Version("v2", "h2", "Aida", AL_ABRIRLO.AddMinutes(1)));
            IServicioDialogos dialogos = DialogosQueConfirman();
            DetallePedidoViewModel vm = await VmCargado(servicio, dialogos);

            await vm.CrearFacturaVentaAsync();

            A.CallTo(() => servicio.cargarPedido("1", NUMERO)).MustHaveHappenedOnceExactly();
            Assert.IsTrue(vm.PedidoCambiadoPorOtro);
            Assert.AreEqual("Aida ha modificado este pedido a las 17:21. Recárguelo antes de guardar.", vm.TextoPedidoCambiadoPorOtro);
        }

        [TestMethod]
        public async Task CrearAlbaranYFacturaSinAlbaran_SoloCambiaLoQueNoEdita_SeRelee()
        {
            IPedidoVentaService servicio = ServicioQueNoFactura(Version("v1", HUELLA), Version("v2", HUELLA));
            A.CallTo(() => servicio.CrearAlbaranVenta("1", NUMERO)).ThrowsAsync(new Exception("No hay líneas que albaranear"));
            IServicioDialogos dialogos = DialogosQueConfirman();
            DetallePedidoViewModel vm = await VmCargado(servicio, dialogos);

            await vm.CrearAlbaranYFacturaVentaAsync();

            A.CallTo(() => servicio.cargarPedido("1", NUMERO)).MustHaveHappenedTwiceExactly();
            Assert.AreEqual("v2", vm.pedido.Model.Version);
        }

        #endregion

        #region «Crear albarán y factura»: qué entra

        [TestMethod]
        public void ConfirmacionAlbaranYFactura_DiceQueVaAlAlbaranQueEntraYQueSeQueda()
        {
            DateTime hoy = new DateTime(2026, 11, 30);
            var lineas = new List<LineaPedidoVentaDTO>
            {
                new LineaPedidoVentaDTO { id = 1, tipoLinea = 1, estado = 2, Albaran = 734471, fechaEntrega = hoy.AddDays(-3), Cantidad = 1, PrecioUnitario = 10, AplicarDescuento = false },
                new LineaPedidoVentaDTO { id = 2, tipoLinea = 1, estado = 1, fechaEntrega = hoy, Cantidad = 1, PrecioUnitario = 20, AplicarDescuento = false },
                new LineaPedidoVentaDTO { id = 3, tipoLinea = 1, estado = 1, fechaEntrega = hoy.AddDays(2), Cantidad = 1, PrecioUnitario = 30, AplicarDescuento = false },
                new LineaPedidoVentaDTO { id = 4, tipoLinea = 1, estado = -1, fechaEntrega = hoy, Cantidad = 1, PrecioUnitario = 40, AplicarDescuento = false },
                new LineaPedidoVentaDTO { id = 5, tipoLinea = 0, estado = 1, fechaEntrega = hoy, texto = "Comentario" }
            };
            decimal importe = lineas[0].Total + lineas[1].Total;

            string texto = DetallePedidoViewModel.TextoConfirmacionCrearAlbaranYFactura(lineas, hoy);

            StringAssert.StartsWith(texto, "Primero se creará el albarán de 1 línea en curso y después la factura de 2 líneas (" +
                importe.ToString("C", System.Globalization.CultureInfo.GetCultureInfo("es-ES")) + "), con 1 que ya estaba en albarán.");
            StringAssert.Contains(texto, "Quedan 2 líneas pendientes o con fecha de entrega posterior que no entran en esta factura.");
            StringAssert.EndsWith(texto, "¿Desea crear el albarán y la factura del pedido?");
        }

        [TestMethod]
        public void ConfirmacionAlbaranYFactura_VentaDeMostrador_SinNadaQueSeQuede()
        {
            DateTime hoy = new DateTime(2026, 11, 30);
            var lineas = new List<LineaPedidoVentaDTO>
            {
                new LineaPedidoVentaDTO { id = 1, tipoLinea = 1, estado = 1, fechaEntrega = hoy, Cantidad = 2, PrecioUnitario = 10, AplicarDescuento = false }
            };

            string texto = DetallePedidoViewModel.TextoConfirmacionCrearAlbaranYFactura(lineas, hoy);

            StringAssert.StartsWith(texto, "Primero se creará el albarán de 1 línea en curso y después la factura de 1 línea (");
            Assert.IsFalse(texto.Contains("Queda"), texto);
            Assert.IsFalse(texto.Contains("ya estaba"), texto);
        }

        #endregion
    }
}

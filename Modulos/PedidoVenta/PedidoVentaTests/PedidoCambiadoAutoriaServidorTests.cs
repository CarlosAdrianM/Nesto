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
    /// Carlos 04/12/26: «cuando he salido de la reunión ponía "Carlos ha modificado este pedido"… yo no he modificado nada». La versión
    /// del pedido cambia con cualquier escritura (picking, procedimientos, jobs), pero quién y cuándo solo con las que los ponen, así que
    /// la API daba el último cambio CON NOMBRE aunque fuera anterior a lo que tenía la pantalla. Lo de Nesto#658 lo comparaba con el
    /// reloj de este PC (30 s de margen); ahora la API da, con la versión, el último cambio con nombre que ya incluye
    /// (PedidoVentaDTO.UltimaModificacion, hora del servidor) y solo se nombra a alguien si el de ahora es posterior.
    /// </summary>
    [TestClass]
    public class PedidoCambiadoAutoriaServidorTests
    {
        private const int NUMERO = 932100;
        private const string HUELLA = "h1";
        private static readonly DateTime HOY = new DateTime(2026, 12, 4);
        private static readonly DateTime SU_ULTIMO_CAMBIO = new DateTime(2026, 12, 4, 9, 50, 0, 123);

        private static PedidoVentaDTO Pedido() => new PedidoVentaDTO
        {
            empresa = "1",
            numero = NUMERO,
            cliente = "15191",
            contacto = "0",
            Version = "v1",
            UltimaModificacion = SU_ULTIMO_CAMBIO,
            Lineas = new List<LineaPedidoVentaDTO>
            {
                new LineaPedidoVentaDTO { id = 1, Producto = "22624", Cantidad = 3, almacen = "ALG", tipoLinea = 1, estado = -1, fechaEntrega = HOY }
            }
        };

        private static VersionPedidoModel Version(string version, string huella, string usuario, DateTime fecha) =>
            new VersionPedidoModel { Version = version, HuellaContenido = huella, Usuario = usuario, Fecha = fecha, Pickings = new List<int>() };

        /// <summary>
        /// Cargado con el reloj de este PC ATRASADO (8:00, cuando el servidor dice 9:50): con lo de Nesto#658 solo, el cambio de las 9:50
        /// parecía posterior a la carga.
        /// </summary>
        private static async Task<DetallePedidoViewModel> VmCargado(params VersionPedidoModel[] versiones)
        {
            IPedidoVentaService servicio = A.Fake<IPedidoVentaService>();
            A.CallTo(() => servicio.cargarPedido("1", NUMERO)).Returns(Pedido());
            A.CallTo(() => servicio.LeerVersionPedido("1", NUMERO)).ReturnsNextFromSequence(versiones);
            IConfiguracion configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.usuario).Returns(@"NUEVAVISION\Carlos");
            var vm = new DetallePedidoViewModel(A.Fake<IServicioNavegacion>(), configuracion, servicio, new WeakReferenceMessenger(),
                A.Fake<IServicioDialogos>(), A.Fake<IAbridorPedidos>(), A.Fake<IServicioAutenticacion>());
            vm.Ahora = () => HOY.AddHours(8);
            vm.Hoy = () => HOY;
            await vm.CargarPedidoAsync(new PedidoVentaModel.ResumenPedido { empresa = "1", numero = NUMERO });
            await vm.RecordarHuellaEnCurso;
            return vm;
        }

        [TestMethod]
        public void AutoriaYaEnLaVersion_SoloSiNoEsPosteriorALaConocida()
        {
            Assert.IsTrue(DetallePedidoViewModel.AutoriaYaEnLaVersion(SU_ULTIMO_CAMBIO, SU_ULTIMO_CAMBIO));
            Assert.IsTrue(DetallePedidoViewModel.AutoriaYaEnLaVersion(SU_ULTIMO_CAMBIO.AddMilliseconds(3), SU_ULTIMO_CAMBIO), "redondeos del JSON");
            Assert.IsFalse(DetallePedidoViewModel.AutoriaYaEnLaVersion(SU_ULTIMO_CAMBIO.AddMinutes(1), SU_ULTIMO_CAMBIO));
            Assert.IsFalse(DetallePedidoViewModel.AutoriaYaEnLaVersion(SU_ULTIMO_CAMBIO, null), "API antigua: como antes");
            Assert.IsFalse(DetallePedidoViewModel.AutoriaYaEnLaVersion(null, SU_ULTIMO_CAMBIO));
        }

        [TestMethod]
        public async Task LaVersionCambiaSinCambiarQuienNiCuando_LaBandaNoNombraANadie()
        {
            // El caso de Carlos: el último cambio con nombre es el suyo de las 9:50, que ya tenía al abrirlo; algo sin autor cambia la versión
            DetallePedidoViewModel vm = await VmCargado(
                Version("v1", HUELLA, "Carlos", SU_ULTIMO_CAMBIO),
                Version("v2", "h2", "Carlos", SU_ULTIMO_CAMBIO));

            await vm.ComprobarVersionPedidoAsync();

            Assert.IsTrue(vm.PedidoCambiadoPorOtro);
            Assert.IsFalse(vm.TextoPedidoCambiadoPorOtro.Contains("Carlos"), vm.TextoPedidoCambiadoPorOtro);
            Assert.IsFalse(vm.TextoPedidoCambiadoPorOtro.Contains("Usted mismo"), vm.TextoPedidoCambiadoPorOtro);
            StringAssert.StartsWith(vm.TextoPedidoCambiadoPorOtro, "Este pedido ha cambiado en el servidor, pero no consta quién");
        }

        [TestMethod]
        public async Task OtraPersonaGuardaDespues_LaBandaConSuNombre()
        {
            DetallePedidoViewModel vm = await VmCargado(
                Version("v1", HUELLA, "Carlos", SU_ULTIMO_CAMBIO),
                Version("v2", "h2", "Aida", HOY.AddHours(10).AddMinutes(30)));

            await vm.ComprobarVersionPedidoAsync();

            Assert.AreEqual("Aida ha modificado este pedido a las 10:30. Recárguelo antes de guardar.", vm.TextoPedidoCambiadoPorOtro);
        }

        [TestMethod]
        public async Task ElMismoUsuarioDespues_UstedMismoNuncaSuNombre()
        {
            DetallePedidoViewModel vm = await VmCargado(
                Version("v1", HUELLA, "Carlos", SU_ULTIMO_CAMBIO),
                Version("v2", "h2", "Carlos", HOY.AddHours(10).AddMinutes(30)));

            await vm.ComprobarVersionPedidoAsync();

            Assert.AreEqual("Usted mismo ha modificado este pedido a las 10:30 desde otra ventana o con otra acción. Recárguelo antes de guardar.",
                vm.TextoPedidoCambiadoPorOtro);
        }

        [TestMethod]
        public async Task AvisoPorSignalRDeOtro_ConSuNombre()
        {
            // «pedidoCambiado» sabe quién ha sido (lo manda el guardado o la acción con su usuario): se nombra
            DetallePedidoViewModel vm = await VmCargado(Version("v1", HUELLA, "Carlos", SU_ULTIMO_CAMBIO));

            vm.ProcesarPedidoCambiado(new PedidoCambiadoAviso { Empresa = "1", Pedido = NUMERO, Version = "v2", Usuario = "Aida", Fecha = HOY.AddHours(10).AddMinutes(30), HuellaContenido = "h2" });

            Assert.AreEqual("Aida ha modificado este pedido a las 10:30. Recárguelo antes de guardar.", vm.TextoPedidoCambiadoPorOtro);
        }

        [TestMethod]
        public void LeerUltimaModificacion_DelCuerpoDelPost()
        {
            Assert.AreEqual(new DateTime(2026, 12, 4, 9, 50, 0), PedidoVentaService.LeerUltimaModificacion("{\"numero\":1,\"UltimaModificacion\":\"2026-12-04T09:50:00\"}"));
            Assert.IsNull(PedidoVentaService.LeerUltimaModificacion("{\"numero\":1}"));
            Assert.IsNull(PedidoVentaService.LeerUltimaModificacion("no es json"));
        }
    }
}

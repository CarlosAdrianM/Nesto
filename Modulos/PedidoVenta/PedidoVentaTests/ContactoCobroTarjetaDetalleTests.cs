using CommunityToolkit.Mvvm.Messaging;
using ControlesUsuario.Dialogs;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Models;
using Nesto.Infrastructure.Services;
using Nesto.Models;
using Nesto.Modulos.PedidoVenta;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace PedidoVentaTests
{
    /// <summary>
    /// Sugerencia 1554 (María José, aprobada por Carlos 02/12/26): en el detalle del pedido, el correo y el móvil del cobro con
    /// tarjeta salen rellenos con los de la ficha del cliente (su contacto), sin pisar lo tecleado y cambiando con el cliente.
    /// </summary>
    [TestClass]
    public class ContactoCobroTarjetaDetalleTests
    {
        private static DatosContactoCobroTarjeta Ficha(string telefono, string correo, bool facturaElectronica = false)
        {
            var datos = new DatosContactoCobroTarjeta { Telefono = telefono };
            datos.Personas.Add(new PersonaContactoCorreo(facturaElectronica ? (short)22 : (short)14, correo));
            return datos;
        }

        private static (DetallePedidoViewModel vm, IPedidoVentaService servicio) Vm()
        {
            IPedidoVentaService servicio = A.Fake<IPedidoVentaService>();
            A.CallTo(() => servicio.LeerContactoCobroTarjeta(A<string>._, A<string>._, A<string>._))
                .Returns(Task.FromResult<DatosContactoCobroTarjeta>(null));
            var vm = new DetallePedidoViewModel(A.Fake<IServicioNavegacion>(), A.Fake<IConfiguracion>(), servicio, new WeakReferenceMessenger(),
                A.Fake<IServicioDialogos>(), A.Fake<IAbridorPedidos>(), A.Fake<IServicioAutenticacion>());
            vm.ServicioFechaEntregaAgencia = A.Fake<IServicioFechaEntregaAgencia>();
            vm.ServicioChequesRegalo = A.Fake<IServicioChequesRegalo>();
            vm.ServicioCupones = A.Fake<IServicioCupones>();
            return (vm, servicio);
        }

        private static PedidoVentaWrapper Pedido(string cliente, string contacto = "0", int numero = 930001) => new PedidoVentaWrapper(new PedidoVentaDTO
        {
            empresa = "1",
            numero = numero,
            cliente = cliente,
            contacto = contacto,
            iva = "G21",
            Lineas = new List<LineaPedidoVentaDTO>()
        });

        private static void Devuelve(IPedidoVentaService servicio, string cliente, string contacto, DatosContactoCobroTarjeta datos)
            => A.CallTo(() => servicio.LeerContactoCobroTarjeta("1", cliente, contacto)).Returns(Task.FromResult(datos));

        [TestMethod]
        public async Task PedidoExistente_SinDatos_SeRellenanConLaFicha()
        {
            var (vm, servicio) = Vm();
            Devuelve(servicio, "15191", "0", Ficha("916281914/+34 612 34 56 78", "info@cliente.es"));

            vm.pedido = Pedido("15191");
            await vm.RellenarContactoCobroTarjetaAsync();

            Assert.AreEqual("info@cliente.es", vm.CobroTarjetaCorreo);
            Assert.AreEqual("612345678", vm.CobroTarjetaMovil);
        }

        [TestMethod]
        public async Task LoTecleadoPorElUsuario_NoSePisa()
        {
            var (vm, servicio) = Vm();
            Devuelve(servicio, "15191", "0", Ficha("612345678", "info@cliente.es"));
            vm.CobroTarjetaCorreo = "otro@correo.es";
            vm.CobroTarjetaMovil = "699999999";

            vm.pedido = Pedido("15191");
            await vm.RellenarContactoCobroTarjetaAsync();

            Assert.AreEqual("otro@correo.es", vm.CobroTarjetaCorreo);
            Assert.AreEqual("699999999", vm.CobroTarjetaMovil);
        }

        [TestMethod]
        public async Task SoloElCampoVacio_SeRellena()
        {
            var (vm, servicio) = Vm();
            Devuelve(servicio, "15191", "0", Ficha("612345678", "info@cliente.es"));
            vm.CobroTarjetaMovil = "699999999";

            vm.pedido = Pedido("15191");
            await vm.RellenarContactoCobroTarjetaAsync();

            Assert.AreEqual("info@cliente.es", vm.CobroTarjetaCorreo);
            Assert.AreEqual("699999999", vm.CobroTarjetaMovil);
        }

        [TestMethod]
        public async Task PedidoNuevo_AlCambiarDeCliente_CambiaLoRellenadoPeroNoLoTecleado()
        {
            var (vm, servicio) = Vm();
            Devuelve(servicio, "15191", "0", Ficha("612345678", "uno@cliente.es"));
            Devuelve(servicio, "20000", "0", Ficha("654321987", "dos@cliente.es"));
            vm.pedido = Pedido("15191", numero: 0);
            await vm.RellenarContactoCobroTarjetaAsync();
            Assert.AreEqual("uno@cliente.es", vm.CobroTarjetaCorreo);

            vm.CobroTarjetaMovil = "699999999"; // lo teclea el usuario
            vm.pedido.cliente = "20000";
            await vm.RellenarContactoCobroTarjetaAsync();

            Assert.AreEqual("dos@cliente.es", vm.CobroTarjetaCorreo);
            Assert.AreEqual("699999999", vm.CobroTarjetaMovil);
        }

        [TestMethod]
        public async Task AlCambiarDeContacto_SeLeeLaFichaDelContacto()
        {
            var (vm, servicio) = Vm();
            Devuelve(servicio, "15191", "0", Ficha("612345678", "uno@cliente.es"));
            Devuelve(servicio, "15191", "1", Ficha("", "contacto1@cliente.es", facturaElectronica: true));
            vm.pedido = Pedido("15191", numero: 0);
            await vm.RellenarContactoCobroTarjetaAsync();

            vm.pedido.contacto = "1";
            await vm.RellenarContactoCobroTarjetaAsync();

            Assert.AreEqual("contacto1@cliente.es", vm.CobroTarjetaCorreo);
            Assert.AreEqual(string.Empty, vm.CobroTarjetaMovil);
        }

        [TestMethod]
        public async Task ConLaMismaFicha_NoSeVuelveAPreguntar()
        {
            var (vm, servicio) = Vm();
            Devuelve(servicio, "15191", "0", Ficha("612345678", "info@cliente.es"));
            vm.pedido = Pedido("15191");
            await vm.RellenarContactoCobroTarjetaAsync();
            await vm.RellenarContactoCobroTarjetaAsync();

            A.CallTo(() => servicio.LeerContactoCobroTarjeta("1", "15191", "0")).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task SiLaFichaNoSePuedeLeer_SeQuedanComoEstaban()
        {
            var (vm, _) = Vm();
            vm.pedido = Pedido("15191");
            await vm.RellenarContactoCobroTarjetaAsync();

            Assert.IsTrue(string.IsNullOrEmpty(vm.CobroTarjetaCorreo));
            Assert.IsTrue(string.IsNullOrEmpty(vm.CobroTarjetaMovil));
        }

        // ELMAH 03/12/26 («No existe el cliente 1/41223/»): con el pedido aún sin contacto no se pregunta por la ficha
        [DataTestMethod]
        [DataRow("")]
        [DataRow("   ")]
        [DataRow(null)]
        public async Task SinContacto_NoSePreguntaPorLaFicha(string contacto)
        {
            var (vm, servicio) = Vm();
            vm.pedido = Pedido("41223", contacto, numero: 0);
            await vm.RellenarContactoCobroTarjetaAsync();

            A.CallTo(() => servicio.LeerContactoCobroTarjeta(A<string>._, A<string>._, A<string>._)).MustNotHaveHappened();
            Assert.IsTrue(string.IsNullOrEmpty(vm.CobroTarjetaCorreo));
        }

        [TestMethod]
        public async Task SinContactoYLuegoConContacto_SePreguntaAlTenerlo()
        {
            var (vm, servicio) = Vm();
            Devuelve(servicio, "41223", "0", Ficha("612345678", "info@cliente.es"));
            vm.pedido = Pedido("41223", "", numero: 0);
            await vm.RellenarContactoCobroTarjetaAsync();

            vm.pedido.contacto = "0";
            await vm.RellenarContactoCobroTarjetaAsync();

            A.CallTo(() => servicio.LeerContactoCobroTarjeta("1", "41223", "0")).MustHaveHappenedOnceExactly();
            Assert.AreEqual("info@cliente.es", vm.CobroTarjetaCorreo);
        }
    }

    /// <summary>ELMAH 03/12/26: el servicio no llama a GetClienteCrear sin empresa, cliente o contacto.</summary>
    [TestClass]
    public class ContactoCobroTarjetaServicioTests
    {
        private class Handler : HttpMessageHandler
        {
            public List<string> Urls { get; } = new List<string>();
            public string Cuerpo = "{\"Telefono\":\"612345678\",\"PersonasContacto\":[{\"CorreoElectronico\":\"info@cliente.es\",\"FacturacionElectronica\":false}]}";

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Urls.Add(request.RequestUri.PathAndQuery);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Cuerpo) });
            }
        }

        private static PedidoVentaService Servicio(Handler handler)
        {
            IClienteApiFactory factory = A.Fake<IClienteApiFactory>();
            A.CallTo(() => factory.Crear()).ReturnsLazily(() => new HttpClient(handler) { BaseAddress = new Uri("https://api.test/api/") });
            return new PedidoVentaService(A.Fake<IConfiguracion>(), A.Fake<IServicioAutenticacion>(), factory);
        }

        [DataTestMethod]
        [DataRow("1", "41223", "")]
        [DataRow("1", "41223", "   ")]
        [DataRow("1", "41223", null)]
        [DataRow("1", " ", "0")]
        [DataRow("", "41223", "0")]
        [DataRow(null, "41223", "0")]
        public async Task ConAlgunoVacio_NoLlamaALaApi_YDevuelveSinDatos(string empresa, string cliente, string contacto)
        {
            var handler = new Handler();

            DatosContactoCobroTarjeta datos = await Servicio(handler).LeerContactoCobroTarjeta(empresa, cliente, contacto);

            Assert.IsNull(datos);
            Assert.AreEqual(0, handler.Urls.Count);
        }

        [TestMethod]
        public async Task ConLosTres_PreguntaPorLaFicha()
        {
            var handler = new Handler();

            DatosContactoCobroTarjeta datos = await Servicio(handler).LeerContactoCobroTarjeta("1 ", "41223 ", "0 ");

            Assert.AreEqual("/api/Clientes/GetClienteCrear?empresa=1&cliente=41223&contacto=0", handler.Urls[0]);
            Assert.AreEqual("612345678", datos.Telefono);
            Assert.AreEqual(1, datos.Personas.Count);
        }
    }
}

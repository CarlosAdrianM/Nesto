using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.Cliente;
using Nesto.Modulos.Cliente.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace ClienteTests
{
    /// <summary>
    /// NestoAPI#879 (corte 3): pestaña «Direcciones» de la ficha. Facturación = ficha principal; entrega por defecto = ContactoDefecto de la
    /// principal; «Usar como entrega por defecto» la cambia (con confirmación). La de facturación no se cambia aquí.
    /// </summary>
    [TestClass]
    public class DireccionesClienteViewModelTests
    {
        private readonly IDireccionesClienteService servicio = A.Fake<IDireccionesClienteService>();
        private readonly IServicioDialogos dialogos = A.Fake<IServicioDialogos>();
        private readonly List<string> errores = new();

        public DireccionesClienteViewModelTests()
        {
            A.CallTo(() => dialogos.ShowError(A<string>.Ignored)).Invokes((string m) => errores.Add(m));
            A.CallTo(() => dialogos.ShowConfirmationAsync(A<string>._, A<string>._)).Returns(true);
        }

        private static List<DireccionClienteModel> Direcciones42143(string entrega = "0") => new()
        {
            new DireccionClienteModel { contacto = "0  ", clientePrincipal = true, esDireccionPorDefecto = entrega == "0", nombre = "LOHÉ ESTUDIO",
                direccion = "CALLE MAYOR, 3", direccionCompleta = "CALLE MAYOR, 3, LOCAL · RÓTULO: LOHÉ ESTUDIO", codigoPostal = "28001", poblacion = "MADRID", provincia = "MADRID" },
            new DireccionClienteModel { contacto = "1  ", esDireccionPorDefecto = entrega == "1", nombre = "LOHÉ ALMACÉN", direccion = "CALLE MENOR, 5" }
        };

        private DireccionesClienteViewModel Pestana() => new(servicio, dialogos);

        [TestMethod]
        public async Task Cargar_MarcaFacturacionYEntrega_ConLaDireccionCompleta()
        {
            A.CallTo(() => servicio.Leer("1", "42143")).Returns(Direcciones42143());
            DireccionesClienteViewModel vm = Pestana();

            await vm.CargarAsync("1  ", "42143     ");

            Assert.AreEqual(2, vm.Direcciones.Count);
            DireccionClienteFila principal = vm.Direcciones[0];
            Assert.AreEqual("0", principal.Contacto);
            Assert.AreEqual("Facturación · Entrega por defecto", principal.Marcas);
            Assert.AreEqual("CALLE MAYOR, 3, LOCAL · RÓTULO: LOHÉ ESTUDIO", principal.Direccion);
            Assert.AreEqual("28001 MADRID (MADRID)", principal.Poblacion);
            Assert.IsFalse(principal.PuedeSerEntregaPorDefecto, "Ya lo es: sin botón");
            Assert.AreEqual(string.Empty, vm.Direcciones[1].Marcas);
            Assert.AreEqual("CALLE MENOR, 5", vm.Direcciones[1].Direccion, "Sin direccionCompleta (API vieja): la de siempre");
            Assert.IsTrue(vm.Direcciones[1].PuedeSerEntregaPorDefecto);
            Assert.IsFalse(vm.HayMensaje);
        }

        [TestMethod]
        public async Task Cargar_SinEntregaPorDefecto_LoDice()
        {
            A.CallTo(() => servicio.Leer("1", "42143")).Returns(Direcciones42143(entrega: null));
            DireccionesClienteViewModel vm = Pestana();
            await vm.CargarAsync("1", "42143");
            StringAssert.Contains(vm.Mensaje, "no tiene ninguna dirección de entrega por defecto");
        }

        [TestMethod]
        public async Task Cargar_ErrorDeLaApi_MensajeSinLanzar()
        {
            A.CallTo(() => servicio.Leer(A<string>._, A<string>._)).ThrowsAsync(new Exception("sin red"));
            DireccionesClienteViewModel vm = Pestana();
            await vm.CargarAsync("1", "42143");
            Assert.AreEqual("sin red", vm.Mensaje);
            Assert.AreEqual(0, vm.Direcciones.Count);
        }

        [TestMethod]
        public async Task HacerEntregaPorDefecto_Confirmado_LlamaALaApiYRecarga()
        {
            A.CallTo(() => servicio.Leer("1", "42143")).ReturnsNextFromSequence(Direcciones42143("0"), Direcciones42143("1"));
            DireccionesClienteViewModel vm = Pestana();
            await vm.CargarAsync("1", "42143");

            await vm.HacerEntregaPorDefectoAsync(vm.Direcciones[1]);

            A.CallTo(() => servicio.CambiarEntregaPorDefecto("1", "42143", "1")).MustHaveHappenedOnceExactly();
            Assert.IsTrue(vm.Direcciones[1].EsEntregaPorDefecto, "Se ha vuelto a leer");
            Assert.AreEqual("Facturación", vm.Direcciones[0].Marcas, "La de facturación sigue siendo la principal");
            StringAssert.Contains(vm.Mensaje, "la del contacto 1");
            Assert.AreEqual(0, errores.Count);
        }

        [TestMethod]
        public async Task HacerEntregaPorDefecto_SinConfirmar_NoHaceNada()
        {
            A.CallTo(() => servicio.Leer("1", "42143")).Returns(Direcciones42143());
            A.CallTo(() => dialogos.ShowConfirmationAsync(A<string>._, A<string>._)).Returns(false);
            DireccionesClienteViewModel vm = Pestana();
            await vm.CargarAsync("1", "42143");

            await vm.HacerEntregaPorDefectoAsync(vm.Direcciones[1]);

            A.CallTo(() => servicio.CambiarEntregaPorDefecto(A<string>._, A<string>._, A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task HacerEntregaPorDefecto_LaQueYaLoEs_NoPregunta()
        {
            A.CallTo(() => servicio.Leer("1", "42143")).Returns(Direcciones42143());
            DireccionesClienteViewModel vm = Pestana();
            await vm.CargarAsync("1", "42143");

            Assert.IsFalse(vm.HacerEntregaPorDefectoCommand.CanExecute(vm.Direcciones[0]));
            await vm.HacerEntregaPorDefectoAsync(vm.Direcciones[0]);

            A.CallTo(() => dialogos.ShowConfirmationAsync(A<string>._, A<string>._)).MustNotHaveHappened();
            A.CallTo(() => servicio.CambiarEntregaPorDefecto(A<string>._, A<string>._, A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task HacerEntregaPorDefecto_LaApiLoRechaza_ErrorDeUsted()
        {
            A.CallTo(() => servicio.Leer("1", "42143")).Returns(Direcciones42143());
            A.CallTo(() => servicio.CambiarEntregaPorDefecto(A<string>._, A<string>._, A<string>._))
                .ThrowsAsync(new Exception("El contacto 1 del cliente 42143 está anulado: no puede ser la dirección de entrega por defecto."));
            DireccionesClienteViewModel vm = Pestana();
            await vm.CargarAsync("1", "42143");

            await vm.HacerEntregaPorDefectoAsync(vm.Direcciones[1]);

            Assert.AreEqual(1, errores.Count);
            StringAssert.StartsWith(errores[0], "No se ha podido cambiar la dirección de entrega por defecto: El contacto 1");
            Assert.IsFalse(vm.EstaOcupado);
        }

        [TestMethod]
        public void TextoConfirmacion_DeUstedConContactoYDireccion()
        {
            var fila = new DireccionClienteFila(Direcciones42143()[1]);
            string texto = DireccionesClienteViewModel.TextoConfirmacion("42143", fila);
            StringAssert.StartsWith(texto, "¿Quiere que la dirección de entrega por defecto del cliente 42143 sea la del contacto 1 (CALLE MENOR, 5)?");
            StringAssert.Contains(texto, "La dirección de facturación no cambia.");
        }

        // ---------- Sugerencia 1518: dirección de facturación ----------

        private static ResultadoDireccionFacturacionModel EnsayoFacturacion(bool hayCambios = true, params string[] avisos) => new()
        {
            Contacto = "1",
            Ensayo = true,
            HayCambios = hayCambios,
            Mensaje = hayCambios
                ? "La dirección de facturación del cliente 42143 dejará de ser la del contacto 0 (CALLE MAYOR, 3, 28001 MADRID) y pasará a ser la del contacto 1 (CALLE MENOR, 5). Las facturas nuevas saldrán con esta dirección; las ya emitidas no cambian."
                : "El contacto 1 ya es la dirección de facturación del cliente 42143: no hay nada que cambiar.",
            Avisos = avisos.ToList()
        };

        private async Task<DireccionesClienteViewModel> PestanaConPermiso(bool puede = true)
        {
            A.CallTo(() => servicio.PuedeCambiarFacturacion()).Returns(new PermisoDireccionFacturacionModel
            {
                PuedeCambiar = puede,
                Motivo = puede ? null : "La dirección de facturación de un cliente solo la cambian Administración, Dirección e Informática. Pídaselo a Administración."
            });
            DireccionesClienteViewModel vm = Pestana();
            await vm.CargarAsync("1", "42143");
            return vm;
        }

        [TestMethod]
        public async Task Facturacion_SinPermiso_NoSeEnsenaNiSePuede()
        {
            A.CallTo(() => servicio.Leer("1", "42143")).Returns(Direcciones42143());
            DireccionesClienteViewModel vm = await PestanaConPermiso(puede: false);

            Assert.IsFalse(vm.PuedeCambiarFacturacion);
            StringAssert.Contains(vm.MotivoNoCambiarFacturacion, "Administración");
            Assert.IsFalse(vm.HacerFacturacionCommand.CanExecute(vm.Direcciones[1]));
            await vm.HacerFacturacionAsync(vm.Direcciones[1]);
            A.CallTo(() => servicio.CambiarFacturacion(A<string>._, A<string>._, A<string>._, A<bool>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Facturacion_PermisoQueFalla_SinBotonYConElPorque()
        {
            A.CallTo(() => servicio.Leer("1", "42143")).Returns(Direcciones42143());
            A.CallTo(() => servicio.PuedeCambiarFacturacion()).ThrowsAsync(new Exception("sin red"));
            DireccionesClienteViewModel vm = Pestana();

            await vm.CargarAsync("1", "42143");

            Assert.IsFalse(vm.PuedeCambiarFacturacion);
            StringAssert.Contains(vm.MotivoNoCambiarFacturacion, "sin red");
            Assert.AreEqual(2, vm.Direcciones.Count, "Las direcciones se cargan igual");
        }

        [TestMethod]
        public async Task Facturacion_ElPermisoSeLeeUnaVez()
        {
            A.CallTo(() => servicio.Leer(A<string>._, A<string>._)).Returns(Direcciones42143());
            DireccionesClienteViewModel vm = await PestanaConPermiso();
            await vm.CargarAsync("1", "42144");
            A.CallTo(() => servicio.PuedeCambiarFacturacion()).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task Facturacion_LaQueYaLoEs_SinBoton()
        {
            A.CallTo(() => servicio.Leer("1", "42143")).Returns(Direcciones42143());
            DireccionesClienteViewModel vm = await PestanaConPermiso();

            Assert.IsFalse(vm.Direcciones[0].PuedeSerFacturacion);
            Assert.IsFalse(vm.HacerFacturacionCommand.CanExecute(vm.Direcciones[0]));
            Assert.IsTrue(vm.HacerFacturacionCommand.CanExecute(vm.Direcciones[1]));
        }

        [TestMethod]
        public async Task Facturacion_Confirmado_EnsayoConfirmacionCambioYRecarga()
        {
            List<DireccionClienteModel> despues = Direcciones42143();
            despues[0].clientePrincipal = false;
            despues[1].clientePrincipal = true;
            A.CallTo(() => servicio.Leer("1", "42143")).ReturnsNextFromSequence(Direcciones42143(), despues);
            A.CallTo(() => servicio.CambiarFacturacion("1", "42143", "1", true)).Returns(EnsayoFacturacion());
            A.CallTo(() => servicio.CambiarFacturacion("1", "42143", "1", false)).Returns(new ResultadoDireccionFacturacionModel
            {
                Contacto = "1", HayCambios = true, Cambiado = true,
                Mensaje = "La dirección de facturación del cliente 42143 es ahora la del contacto 1 (CALLE MENOR, 5)."
            });
            string confirmacion = null;
            A.CallTo(() => dialogos.ShowConfirmationAsync(A<string>._, A<string>._)).Invokes((string t, string m) => confirmacion = m).Returns(true);
            DireccionesClienteViewModel vm = await PestanaConPermiso();

            await vm.HacerFacturacionAsync(vm.Direcciones[1]);

            StringAssert.Contains(confirmacion, "dejará de ser la del contacto 0");
            StringAssert.Contains(confirmacion, "Las facturas nuevas saldrán con esta dirección");
            A.CallTo(() => servicio.CambiarFacturacion("1", "42143", "1", true)).MustHaveHappenedOnceExactly()
                .Then(A.CallTo(() => servicio.CambiarFacturacion("1", "42143", "1", false)).MustHaveHappenedOnceExactly());
            Assert.IsTrue(vm.Direcciones[1].EsFacturacion, "Se ha vuelto a leer");
            Assert.IsFalse(vm.Direcciones[0].EsFacturacion);
            StringAssert.Contains(vm.Mensaje, "es ahora la del contacto 1");
            Assert.AreEqual(0, errores.Count);
            Assert.IsFalse(vm.EstaOcupado);
        }

        [TestMethod]
        public async Task Facturacion_SinConfirmar_SoloElEnsayo()
        {
            A.CallTo(() => servicio.Leer("1", "42143")).Returns(Direcciones42143());
            A.CallTo(() => servicio.CambiarFacturacion("1", "42143", "1", true)).Returns(EnsayoFacturacion());
            A.CallTo(() => dialogos.ShowConfirmationAsync(A<string>._, A<string>._)).Returns(false);
            DireccionesClienteViewModel vm = await PestanaConPermiso();

            await vm.HacerFacturacionAsync(vm.Direcciones[1]);

            A.CallTo(() => servicio.CambiarFacturacion(A<string>._, A<string>._, A<string>._, false)).MustNotHaveHappened();
            Assert.IsFalse(vm.EstaOcupado);
        }

        [TestMethod]
        public async Task Facturacion_EnsayoSinCambios_NoPreguntaYLoDice()
        {
            A.CallTo(() => servicio.Leer("1", "42143")).Returns(Direcciones42143());
            A.CallTo(() => servicio.CambiarFacturacion("1", "42143", "1", true)).Returns(EnsayoFacturacion(hayCambios: false));
            DireccionesClienteViewModel vm = await PestanaConPermiso();

            await vm.HacerFacturacionAsync(vm.Direcciones[1]);

            A.CallTo(() => dialogos.ShowConfirmationAsync(A<string>._, A<string>._)).MustNotHaveHappened();
            A.CallTo(() => servicio.CambiarFacturacion(A<string>._, A<string>._, A<string>._, false)).MustNotHaveHappened();
            StringAssert.Contains(vm.Mensaje, "no hay nada que cambiar");
        }

        [TestMethod]
        public async Task Facturacion_LaApiLoRechaza_ErrorDeUsted()
        {
            A.CallTo(() => servicio.Leer("1", "42143")).Returns(Direcciones42143());
            A.CallTo(() => servicio.CambiarFacturacion(A<string>._, A<string>._, A<string>._, true))
                .ThrowsAsync(new Exception("El contacto 1 del cliente 42143 está anulado: no puede ser la dirección de facturación."));
            DireccionesClienteViewModel vm = await PestanaConPermiso();

            await vm.HacerFacturacionAsync(vm.Direcciones[1]);

            Assert.AreEqual(1, errores.Count);
            StringAssert.StartsWith(errores[0], "No se ha podido preparar el cambio de la dirección de facturación: El contacto 1");
            A.CallTo(() => dialogos.ShowConfirmationAsync(A<string>._, A<string>._)).MustNotHaveHappened();
            Assert.IsFalse(vm.EstaOcupado);
        }

        [TestMethod]
        public void Facturacion_TextoConfirmacion_ConAvisos()
        {
            string texto = DireccionesClienteViewModel.TextoConfirmacionFacturacion(EnsayoFacturacion(true, "El contacto 1 no tiene NIF: las facturas saldrían sin él."));

            StringAssert.StartsWith(texto, "La dirección de facturación del cliente 42143 dejará de ser");
            StringAssert.Contains(texto, "• El contacto 1 no tiene NIF");
            StringAssert.EndsWith(texto, "¿Quiere cambiar la dirección de facturación?");
        }

        [TestMethod]
        public void Facturacion_Servicio_UrlYRutaDesconocida()
        {
            Assert.AreEqual("Clientes/1/42143/DireccionFacturacion?ensayo=true", DireccionesClienteService.UrlCambiarFacturacion(" 1", "42143 ", true));
            Assert.AreEqual("Clientes/1/42143/DireccionFacturacion?ensayo=false", DireccionesClienteService.UrlCambiarFacturacion(null, "42143", false));
            Assert.IsTrue(DireccionesClienteService.EsRutaDesconocida(System.Net.HttpStatusCode.NotFound,
                "{\"Message\":\"No HTTP resource was found that matches the request URI\"}"));
            Assert.IsFalse(DireccionesClienteService.EsRutaDesconocida(System.Net.HttpStatusCode.NotFound, "{\"Message\":\"El contacto 7 no es del cliente 42143.\"}"));
            Assert.IsFalse(DireccionesClienteService.EsRutaDesconocida(System.Net.HttpStatusCode.Forbidden, ""));
        }

        [TestMethod]
        public void Servicio_UrlYMensajes()
        {
            Assert.AreEqual("PlantillaVentas/DireccionesEntrega?empresa=1&clienteDirecciones=42143", DireccionesClienteService.UrlLeer("1 ", " 42143"));
            Assert.IsTrue(DireccionesClienteService.EsMensajeDeLaApi("\"No existe el cliente 99999.\""));
            Assert.IsFalse(DireccionesClienteService.EsMensajeDeLaApi("{\"Message\":\"No HTTP resource was found that matches the request URI\"}"));
        }
    }
}

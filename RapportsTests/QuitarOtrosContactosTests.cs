using CommunityToolkit.Mvvm.Messaging;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.Cliente;
using Nesto.Modulos.Rapports;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace RapportsTests
{
    /// <summary>
    /// Sugerencia 752 (Alberto Sancho; caso del 39617, Carlos 14/12/26): con «Quitar de mi listado», si el vendedor lleva más contactos
    /// de la ficha se le pregunta (nunca se quitan solos). «Sí» = se mandan en OtrosContactos; «No», sin más contactos o si la consulta
    /// falla = solo el del rapport, como siempre.
    /// </summary>
    [TestClass]
    public class QuitarOtrosContactosTests
    {
        private static (RapportViewModel vm, IServicioDialogos dialogo, IRapportService servicio) CrearViewModel(bool contestaSi)
        {
            var configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.leerParametro(A<string>._, A<string>._)).Returns(Task.FromResult("DLO"));
            A.CallTo(() => configuracion.usuario).Returns("dlopez");
            var dialogo = A.Fake<IServicioDialogos>();
            // El motivo: sin contestar (Cancel)
            A.CallTo(() => dialogo.ShowDialog(A<string>._, A<ParametrosDialogo>._, A<Action<ResultadoDialogo>>._))
                .Invokes((string nombre, ParametrosDialogo parametros, Action<ResultadoDialogo> callback) => callback(new ResultadoDialogo(ResultadoBoton.Cancel)));
            A.CallTo(() => dialogo.ShowConfirmationAnswer(RapportViewModel.TITULO_OTROS_CONTACTOS, A<string>._, true)).Returns(contestaSi);
            var servicio = A.Fake<IRapportService>();
            A.CallTo(() => servicio.crearRapport(A<SeguimientoClienteDTO>._)).Returns(Task.FromResult("Guardado"));
            var vm = new RapportViewModel(configuracion, servicio, dialogo, new WeakReferenceMessenger())
            {
                rapport = new SeguimientoClienteDTO { Usuario = "dlopez", Empresa = "1", Cliente = "39617", Contacto = "1" },
                ClienteCompleto = new ControlesUsuario.Models.ClienteDTO { cliente = "39617", contacto = "1", estado = 0 },
                QuitarDeMiListado = true
            };
            return (vm, dialogo, servicio);
        }

        private static List<OtroContactoDejarDeVisitar> ElContacto0() => new List<OtroContactoDejarDeVisitar>
        {
            new OtroContactoDejarDeVisitar { Contacto = "0  ", Nombre = "Centro Sol", Direccion = "Calle Mayor 1, Madrid" }
        };

        [TestMethod]
        public void LlevaOtroContacto_DiceSi_SeMandaEnOtrosContactos()
        {
            var (vm, dialogo, servicio) = CrearViewModel(contestaSi: true);
            A.CallTo(() => servicio.LeerOtrosContactosDejarDeVisitar(vm.rapport)).Returns(Task.FromResult(ElContacto0()));

            vm.cmdGuardarCambios.Execute(null);

            A.CallTo(() => dialogo.ShowConfirmationAnswer(RapportViewModel.TITULO_OTROS_CONTACTOS,
                A<string>.That.Contains("Contacto 0 · Centro Sol (Calle Mayor 1, Madrid)"), true)).MustHaveHappenedOnceExactly();
            A.CallTo(() => servicio.QuitarDeMiListadoConOtrosContactos(vm.rapport, A<string>._, A<string>._, null, null,
                A<List<string>>.That.Matches(l => l.Count == 1 && l[0] == "0"))).MustHaveHappenedOnceExactly();
            A.CallTo(() => servicio.QuitarDeMiListado(A<SeguimientoClienteDTO>._, A<string>._, A<string>._, A<string>._, A<string>._)).MustNotHaveHappened();
            Assert.IsFalse(vm.QuitarDeMiListado);
        }

        [TestMethod]
        public void LlevaOtroContacto_DiceNo_SoloElDelRapportComoSiempre()
        {
            var (vm, _, servicio) = CrearViewModel(contestaSi: false);
            A.CallTo(() => servicio.LeerOtrosContactosDejarDeVisitar(vm.rapport)).Returns(Task.FromResult(ElContacto0()));

            vm.cmdGuardarCambios.Execute(null);

            A.CallTo(() => servicio.QuitarDeMiListado(vm.rapport, A<string>._, A<string>._, null, null)).MustHaveHappenedOnceExactly();
            A.CallTo(() => servicio.QuitarDeMiListadoConOtrosContactos(A<SeguimientoClienteDTO>._, A<string>._, A<string>._, A<string>._, A<string>._, A<List<string>>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public void SinMasContactos_NoSePregunta()
        {
            var (vm, dialogo, servicio) = CrearViewModel(contestaSi: true);
            A.CallTo(() => servicio.LeerOtrosContactosDejarDeVisitar(vm.rapport)).Returns(Task.FromResult(new List<OtroContactoDejarDeVisitar>()));

            vm.cmdGuardarCambios.Execute(null);

            A.CallTo(() => dialogo.ShowConfirmationAnswer(A<string>._, A<string>._, A<bool>._)).MustNotHaveHappened();
            A.CallTo(() => servicio.QuitarDeMiListado(vm.rapport, A<string>._, A<string>._, null, null)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void SiLaConsultaFalla_NoBloquea_YSeQuitaElDelRapport()
        {
            var (vm, dialogo, servicio) = CrearViewModel(contestaSi: true);
            A.CallTo(() => servicio.LeerOtrosContactosDejarDeVisitar(A<SeguimientoClienteDTO>._)).Throws(new Exception("sin conexión"));

            vm.cmdGuardarCambios.Execute(null);

            A.CallTo(() => servicio.QuitarDeMiListado(vm.rapport, A<string>._, A<string>._, null, null)).MustHaveHappenedOnceExactly();
            A.CallTo(() => dialogo.ShowError(A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public void SiLaApiNoLoTiene_Nothing_ComoSiempre()
        {
            var (vm, dialogo, servicio) = CrearViewModel(contestaSi: true);
            A.CallTo(() => servicio.LeerOtrosContactosDejarDeVisitar(A<SeguimientoClienteDTO>._)).Returns(Task.FromResult<List<OtroContactoDejarDeVisitar>>(null));

            vm.cmdGuardarCambios.Execute(null);

            A.CallTo(() => dialogo.ShowConfirmationAnswer(A<string>._, A<string>._, A<bool>._)).MustNotHaveHappened();
            A.CallTo(() => servicio.QuitarDeMiListado(vm.rapport, A<string>._, A<string>._, null, null)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void SinQuitarDeMiListado_NiSeConsulta()
        {
            var (vm, _, servicio) = CrearViewModel(contestaSi: true);
            vm.QuitarDeMiListado = false;

            vm.cmdGuardarCambios.Execute(null);

            A.CallTo(() => servicio.LeerOtrosContactosDejarDeVisitar(A<SeguimientoClienteDTO>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public void TextoPregunta_DeUsted_SingularYPlural()
        {
            var rapport = new SeguimientoClienteDTO { Cliente = "39617 ", Contacto = "1 " };
            string uno = RapportViewModel.TextoPreguntaOtrosContactos(rapport, ElContacto0());
            var dos = ElContacto0();
            dos.Add(new OtroContactoDejarDeVisitar { Contacto = "2", Nombre = "Otro" });
            string varios = RapportViewModel.TextoPreguntaOtrosContactos(rapport, dos);

            StringAssert.Contains(uno, "Usted lleva también este contacto del cliente 39617:");
            StringAssert.Contains(uno, "¿Quiere quitarlo también de su listado?");
            StringAssert.Contains(uno, "solo se quita el contacto 1 del rapport");
            StringAssert.Contains(varios, "estos contactos");
            StringAssert.Contains(varios, "¿Quiere quitarlos también");
            StringAssert.Contains(varios, "Contacto 2 · Otro");
        }

        [TestMethod]
        public void Descripcion_ContactoEnEstado7_DiceQueSoloSeCambiaElVendedor()
        {
            // NestoAPI 9b74c407: el 0 del 39617 estaba en 7; la pregunta «¿Quiere quitarlos también de su listado?» no es exacta para él
            var json = "[{\"Contacto\":\"0  \",\"Nombre\":\"Centro Sol\",\"Direccion\":\"Calle Mayor 1, Madrid\",\"SoloVendedor\":true," +
                "\"QueSeHara\":\"Está en estado 7 (comisiona sin visita): solo se le cambia el vendedor, como al del rapport; su estado no se toca.\"}," +
                "{\"Contacto\":\"2\",\"Nombre\":\"Otro\",\"SoloVendedor\":false,\"QueSeHara\":\"Se quita de su listado, como el contacto del rapport.\"}]";
            var contactos = Newtonsoft.Json.JsonConvert.DeserializeObject<List<OtroContactoDejarDeVisitar>>(json);

            Assert.AreEqual("Contacto 0 · Centro Sol (Calle Mayor 1, Madrid) — Está en estado 7 (comisiona sin visita): solo se le cambia el vendedor, como al del rapport; su estado no se toca.",
                contactos[0].Descripcion);
            Assert.AreEqual("Contacto 2 · Otro", contactos[1].Descripcion, "el que se quita de verdad, como antes");
            StringAssert.Contains(RapportViewModel.TextoPreguntaOtrosContactos(new SeguimientoClienteDTO { Cliente = "39617", Contacto = "1" }, contactos),
                "— Está en estado 7 (comisiona sin visita)");
        }

        [TestMethod]
        public void Descripcion_ApiAnterior_SinLosCamposNuevos_ComoAntes()
        {
            var contactos = Newtonsoft.Json.JsonConvert.DeserializeObject<List<OtroContactoDejarDeVisitar>>(
                "[{\"Contacto\":\"0\",\"Nombre\":\"Centro Sol\",\"Direccion\":\"Calle Mayor 1, Madrid\"}]");

            Assert.IsFalse(contactos[0].SoloVendedor);
            Assert.AreEqual("Contacto 0 · Centro Sol (Calle Mayor 1, Madrid)", contactos[0].Descripcion);
        }

        [TestMethod]
        public void Url_YClienteCrear_SinOtrosNoViaja()
        {
            Assert.AreEqual("Clientes/DejarDeVisitar/OtrosContactos?empresa=1&cliente=39617&contacto=1&vendedor=DLO",
                RapportService.UrlOtrosContactosDejarDeVisitar("1 ", "39617 ", "1 ", "DLO "));
            Assert.IsNull(JObject.FromObject(new ClienteCrear()).Property("OtrosContactos"), "sin otros contactos el PUT es el de siempre");
            Assert.IsNotNull(JObject.FromObject(new ClienteCrear { OtrosContactos = new List<string> { "0" } }).Property("OtrosContactos"));
        }
    }
}

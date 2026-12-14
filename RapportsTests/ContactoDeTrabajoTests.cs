using CommunityToolkit.Mvvm.Messaging;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.Rapports;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace RapportsTests
{
    /// <summary>
    /// Sugerencia 1610 (jefe de ventas; decisión de Carlos 04/12/26): al guardar un rapport NUEVO, se pregunta a la API por el contacto «de
    /// trabajo» (GET api/SeguimientosClientes/ContactoDeTrabajo) antes de guardar. Uno → se propone (pudiendo quedarse en el actual);
    /// varios → se elige; ninguno → se avisa; ya lo es o no es vendedor → nada. Cancelar no guarda; si la API falla, se guarda como siempre.
    /// </summary>
    [TestClass]
    public class ContactoDeTrabajoTests
    {
        private const string TITULO = RapportViewModel.TITULO_CONTACTO_DE_TRABAJO;

        private static (RapportViewModel vm, IServicioDialogos dialogo, IRapportService servicio) CrearViewModel(ContactoDeTrabajoRespuesta respuesta,
            int id = 0, short estadoContactoActual = 7)
        {
            var configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.leerParametro(A<string>._, A<string>._)).Returns(Task.FromResult("DLO"));
            A.CallTo(() => configuracion.usuario).Returns("dlopez");
            var dialogo = A.Fake<IServicioDialogos>();
            var servicio = A.Fake<IRapportService>();
            A.CallTo(() => servicio.crearRapport(A<SeguimientoClienteDTO>._)).Returns(Task.FromResult("Guardado"));
            A.CallTo(() => servicio.LeerContactoDeTrabajo(A<SeguimientoClienteDTO>._)).Returns(Task.FromResult(respuesta));
            var vm = new RapportViewModel(configuracion, servicio, dialogo, new WeakReferenceMessenger())
            {
                rapport = new SeguimientoClienteDTO { Id = id, Usuario = "dlopez", Empresa = "1", Cliente = "39617", Contacto = "1", Comentarios = "Le interesa la presoterapia" },
                ClienteCompleto = new ControlesUsuario.Models.ClienteDTO { cliente = "39617", contacto = "1", estado = estadoContactoActual, vendedor = "JE" }
            };
            return (vm, dialogo, servicio);
        }

        private static ContactoDeTrabajo Contacto(string contacto, string vendedor = "DLO")
            => new ContactoDeTrabajo { Contacto = contacto, Nombre = "CENTRO SOL " + contacto, Direccion = "Calle Mayor " + contacto + ", Madrid", Estado = 0, Vendedor = vendedor };

        private static ContactoDeTrabajoRespuesta Proponer() => new ContactoDeTrabajoRespuesta
        {
            Accion = ContactoDeTrabajoRespuesta.PROPONER,
            Contactos = new List<ContactoDeTrabajo> { Contacto("0") },
            Mensaje = "Este rapport se va a registrar en el contacto 0 — CENTRO SOL 0, Calle Mayor 0, Madrid. ¿Es correcto?"
        };

        private static ContactoDeTrabajoRespuesta Elegir() => new ContactoDeTrabajoRespuesta
        {
            Accion = ContactoDeTrabajoRespuesta.ELEGIR,
            Contactos = new List<ContactoDeTrabajo> { Contacto("0"), Contacto("2", "ASH") },
            Mensaje = "Este cliente tiene 2 contactos en estado 0 (visita presencial) … ¿En cuál quiere registrar el rapport?"
        };

        private static ContactoDeTrabajoRespuesta Avisar() => new ContactoDeTrabajoRespuesta
        {
            Accion = ContactoDeTrabajoRespuesta.AVISAR,
            Mensaje = "Este cliente no tiene ningún contacto en estado 0 (visita presencial)."
        };

        private static void SeGuardaEn(IRapportService servicio, RapportViewModel vm, string contacto)
        {
            A.CallTo(() => servicio.crearRapport(vm.rapport)).MustHaveHappenedOnceExactly();
            Assert.AreEqual(contacto, vm.rapport.Contacto);
        }

        private static void NoSeGuarda(IRapportService servicio, RapportViewModel vm)
        {
            A.CallTo(() => servicio.crearRapport(A<SeguimientoClienteDTO>._)).MustNotHaveHappened();
            Assert.AreEqual("1", vm.rapport.Contacto);
            Assert.AreEqual("Le interesa la presoterapia", vm.rapport.Comentarios, "no se pierde lo escrito");
            Assert.IsTrue(vm.cmdGuardarCambios.CanExecute(null), "puede volver a guardar");
        }

        // ---------- Uno: se propone ----------

        [TestMethod]
        public void Proponer_DiceSi_SeGuardaEnElDeTrabajo_ConSuVendedor()
        {
            var (vm, dialogo, servicio) = CrearViewModel(Proponer());
            A.CallTo(() => dialogo.ShowConfirmationAnswer(TITULO, A<string>._)).Returns(true);

            vm.cmdGuardarCambios.Execute(null);

            SeGuardaEn(servicio, vm, "0");
            Assert.AreEqual("DLO", vm.VendedorEstetica, "para «Quitar de mi listado», el vendedor del contacto elegido");
            A.CallTo(() => dialogo.ShowConfirmationAnswer(TITULO,
                A<string>.That.Contains("Este rapport se va a registrar en el contacto 0 — CENTRO SOL 0, Calle Mayor 0, Madrid. ¿Es correcto?"))).MustHaveHappenedOnceExactly();
            A.CallTo(() => dialogo.ShowConfirmationAnswer("Contacto en estado 7", A<string>._, A<bool>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public void Proponer_DiceNo_YSeQuedaEnElActual_SeGuardaDondeEstaba()
        {
            var (vm, dialogo, servicio) = CrearViewModel(Proponer());
            A.CallTo(() => dialogo.ShowConfirmationAnswer(TITULO, A<string>._)).Returns(false);
            A.CallTo(() => dialogo.ShowConfirmationAnswer(TITULO, A<string>.That.Contains("en el contacto 1, desde el que ha empezado"), true)).Returns(true);

            vm.cmdGuardarCambios.Execute(null);

            SeGuardaEn(servicio, vm, "1");
            Assert.AreEqual("JE", vm.VendedorEstetica);
        }

        [TestMethod]
        public void Proponer_DiceNoALasDos_NoSeGuarda_NiSePierdeNada()
        {
            var (vm, dialogo, servicio) = CrearViewModel(Proponer());
            A.CallTo(() => dialogo.ShowConfirmationAnswer(TITULO, A<string>._)).Returns(false);
            A.CallTo(() => dialogo.ShowConfirmationAnswer(TITULO, A<string>._, true)).Returns(false);

            vm.cmdGuardarCambios.Execute(null);

            NoSeGuarda(servicio, vm);
        }

        // ---------- Varios: se elige ----------

        [TestMethod]
        public void Elegir_UnoDeLaLista_SeGuardaEnEse()
        {
            var (vm, dialogo, servicio) = CrearViewModel(Elegir());
            A.CallTo(() => dialogo.GetText(TITULO, A<string>._, "0")).Returns(" 2 ");

            vm.cmdGuardarCambios.Execute(null);

            SeGuardaEn(servicio, vm, "2");
            Assert.AreEqual("ASH", vm.VendedorEstetica);
            A.CallTo(() => dialogo.GetText(TITULO, A<string>.That.Contains("Contacto 2 · CENTRO SOL 2 (Calle Mayor 2, Madrid)"), "0")).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void Elegir_ElActual_SeGuardaDondeEstaba()
        {
            var (vm, dialogo, servicio) = CrearViewModel(Elegir());
            A.CallTo(() => dialogo.GetText(TITULO, A<string>._, A<string>._)).Returns("1");

            vm.cmdGuardarCambios.Execute(null);

            SeGuardaEn(servicio, vm, "1");
        }

        [TestMethod]
        public void Elegir_Cancela_NoSeGuarda()
        {
            var (vm, dialogo, servicio) = CrearViewModel(Elegir());
            A.CallTo(() => dialogo.GetText(TITULO, A<string>._, A<string>._)).Returns(null);

            vm.cmdGuardarCambios.Execute(null);

            NoSeGuarda(servicio, vm);
        }

        [TestMethod]
        public void Elegir_UnoQueNoEstaEnLaLista_SeDice_YNoSeGuarda()
        {
            var (vm, dialogo, servicio) = CrearViewModel(Elegir());
            A.CallTo(() => dialogo.GetText(TITULO, A<string>._, A<string>._)).Returns("7");

            vm.cmdGuardarCambios.Execute(null);

            NoSeGuarda(servicio, vm);
            A.CallTo(() => dialogo.ShowError(A<string>.That.Contains("El contacto 7 no es ninguno de los propuestos"))).MustHaveHappenedOnceExactly();
        }

        // ---------- Ninguno: se avisa ----------

        [TestMethod]
        public void Avisar_DiceSi_SeGuardaEnElActual_SinVolverAPreguntarPorEl7()
        {
            var (vm, dialogo, servicio) = CrearViewModel(Avisar());
            A.CallTo(() => dialogo.ShowConfirmationAnswer(TITULO, A<string>.That.Contains("no tiene ningún contacto en estado 0"))).Returns(true);

            vm.cmdGuardarCambios.Execute(null);

            SeGuardaEn(servicio, vm, "1");
            A.CallTo(() => dialogo.ShowConfirmationAnswer("Contacto en estado 7", A<string>._, A<bool>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public void Avisar_DiceNo_NoSeGuarda()
        {
            var (vm, dialogo, servicio) = CrearViewModel(Avisar());
            A.CallTo(() => dialogo.ShowConfirmationAnswer(TITULO, A<string>._)).Returns(false);

            vm.cmdGuardarCambios.Execute(null);

            NoSeGuarda(servicio, vm);
        }

        // ---------- Nada, fallos y rapports ya guardados ----------

        [TestMethod]
        public void Nada_NoSePreguntaPorElContacto_YLaPreguntaDelEstado7SigueComoAntes()
        {
            var (vm, dialogo, servicio) = CrearViewModel(new ContactoDeTrabajoRespuesta { Accion = ContactoDeTrabajoRespuesta.NADA });
            A.CallTo(() => dialogo.ShowConfirmationAnswer("Contacto en estado 7", A<string>._, true)).Returns(true);

            vm.cmdGuardarCambios.Execute(null);

            SeGuardaEn(servicio, vm, "1");
            A.CallTo(() => dialogo.ShowConfirmationAnswer(TITULO, A<string>._)).MustNotHaveHappened();
            A.CallTo(() => dialogo.GetText(A<string>._, A<string>._, A<string>._)).MustNotHaveHappened();
            A.CallTo(() => dialogo.ShowConfirmationAnswer("Contacto en estado 7", A<string>._, true)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void SiLaApiFalla_SeGuardaComoSiempre_SinMensaje()
        {
            var (vm, dialogo, servicio) = CrearViewModel(null, estadoContactoActual: 0);
            A.CallTo(() => servicio.LeerContactoDeTrabajo(A<SeguimientoClienteDTO>._)).Throws(new Exception("sin conexión"));

            vm.cmdGuardarCambios.Execute(null);

            SeGuardaEn(servicio, vm, "1");
            A.CallTo(() => dialogo.ShowError(A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public void SiLaApiNoLoTiene_Nothing_SeGuardaComoSiempre()
        {
            var (vm, dialogo, servicio) = CrearViewModel(null, estadoContactoActual: 0);

            vm.cmdGuardarCambios.Execute(null);

            SeGuardaEn(servicio, vm, "1");
            A.CallTo(() => dialogo.ShowConfirmationAnswer(A<string>._, A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public void RapportYaGuardado_NiSeConsulta()
        {
            var (vm, _, servicio) = CrearViewModel(Proponer(), id: 4711, estadoContactoActual: 0);

            vm.cmdGuardarCambios.Execute(null);

            A.CallTo(() => servicio.LeerContactoDeTrabajo(A<SeguimientoClienteDTO>._)).MustNotHaveHappened();
            SeGuardaEn(servicio, vm, "1");
        }

        // ---------- Servicio y modelo ----------

        [TestMethod]
        public void Url_DelGet()
        {
            Assert.AreEqual("SeguimientosClientes/ContactoDeTrabajo?empresa=1&cliente=39617&contacto=1",
                RapportService.UrlContactoDeTrabajo("1 ", " 39617", "1  "));
        }

        [TestMethod]
        public void LaRespuestaDeLaApi_SeLee()
        {
            const string json = "{\"Accion\":\"Proponer\",\"Contactos\":[{\"Contacto\":\"0\",\"Nombre\":\"CENTRO SOL\",\"Direccion\":\"Calle Mayor 1, Madrid\",\"Estado\":0,\"Vendedor\":\"DLO\"}]," +
                "\"ContactoActual\":{\"Contacto\":\"1\",\"Estado\":7},\"EstadoDeTrabajo\":0,\"Mensaje\":\"¿Es correcto?\"}";

            ContactoDeTrabajoRespuesta r = JsonConvert.DeserializeObject<ContactoDeTrabajoRespuesta>(json);

            Assert.AreEqual(ContactoDeTrabajoRespuesta.PROPONER, r.Accion);
            Assert.AreEqual("Contacto 0 · CENTRO SOL (Calle Mayor 1, Madrid)", r.Contactos[0].Descripcion);
            Assert.AreEqual((short)7, r.ContactoActual.Estado);
            Assert.AreEqual((short)0, r.EstadoDeTrabajo);
        }

        [TestMethod]
        public void ElContactoDelRapport_AvisaAlCambiar_ParaQueLoEnseneElSelector()
        {
            var rapport = new SeguimientoClienteDTO { Contacto = "1" };
            var cambios = new List<string>();
            rapport.PropertyChanged += (s, e) => cambios.Add(e.PropertyName);

            rapport.Contacto = "0";
            rapport.Contacto = "0";

            CollectionAssert.AreEqual(new[] { "Contacto" }, cambios);
        }
    }
}

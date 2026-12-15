using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Modulos.Cliente;
using Newtonsoft.Json;
using ClienteCrear = Nesto.Modulos.Cliente.ClienteCrear;
using PersonaContactoDTO = Nesto.Modulos.Cliente.PersonaContactoDTO;

namespace ClienteTests
{
    /// <summary>
    /// Sugerencia 1687 (OK de Carlos 15/12/26): marcar «Facturación Electrónica» en una persona que ya existe con otro cargo (no el de
    /// por defecto ni el 22) pregunta antes, con «No» por defecto; con «No» la casilla vuelve a quedar sin marcar.
    /// </summary>
    [TestClass]
    public class CargoFacturacionElectronicaTests
    {
        private const short CARGO_AGENCIA = 26;

        private readonly IServicioDialogos dialogos = A.Fake<IServicioDialogos>();
        private readonly IClienteService servicio = A.Fake<IClienteService>();

        private CrearClienteViewModel Vm() => new CrearClienteViewModel(A.Fake<IServicioNavegacion>(), A.Fake<IConfiguracion>(), servicio, new WeakReferenceMessenger(), dialogos);

        private static PersonaContactoDTO Persona(int numero, short? cargo, string descripcion = null) =>
            new PersonaContactoDTO { Numero = numero, Nombre = "EVA", CorreoElectronico = "eva@ejemplo.com", Cargo = cargo, CargoDescripcion = descripcion };

        /// <summary>Lo que hace la casilla al hacer clic: primero cambia el valor (binding) y después lanza el comando.</summary>
        private static void Clic(CrearClienteViewModel vm, PersonaContactoDTO persona)
        {
            persona.FacturacionElectronica = !persona.FacturacionElectronica;
            vm.MarcarFacturacionElectronicaCommand.Execute(persona);
        }

        private void Responde(bool respuesta) =>
            A.CallTo(() => dialogos.ShowConfirmationAnswer(A<string>._, A<string>._, A<bool>._)).Returns(respuesta);

        [TestMethod]
        public void PersonaExistenteConOtroCargo_Pregunta_ConNoPorDefecto_YDiceQuePierdeElCargo()
        {
            Responde(true);
            PersonaContactoDTO persona = Persona(2, CARGO_AGENCIA, "Agencia");

            Clic(Vm(), persona);

            A.CallTo(() => dialogos.ShowConfirmationAnswer(ReglaCargoFacturacionElectronica.TITULO,
                A<string>.That.Matches(m => m.Contains("EVA") && m.Contains("«Agencia»") && m.Contains("un solo cargo")
                    && m.Contains("no lo recuperará") && m.Contains("añada otra persona")),
                true)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void RespondeNo_LaCasillaVuelveASinMarcar_YAvisaDelCambio()
        {
            Responde(false);
            PersonaContactoDTO persona = Persona(2, CARGO_AGENCIA, "Agencia");
            var cambios = new List<string>();
            persona.PropertyChanged += (s, e) => cambios.Add(e.PropertyName);

            Clic(Vm(), persona);

            Assert.IsFalse(persona.FacturacionElectronica);
            Assert.AreEqual(2, cambios.Count(c => c == nameof(PersonaContactoDTO.FacturacionElectronica)), "Marcada por el clic y desmarcada por el «No»: la casilla se entera");
        }

        [TestMethod]
        public void RespondeSi_SeQuedaMarcada()
        {
            Responde(true);
            PersonaContactoDTO persona = Persona(2, CARGO_AGENCIA, "Agencia");

            Clic(Vm(), persona);

            Assert.IsTrue(persona.FacturacionElectronica);
        }

        [TestMethod]
        public void PersonaNueva_NoPregunta()
        {
            PersonaContactoDTO persona = new PersonaContactoDTO(); // como la que añade «Añadir Nueva Persona de Contacto»

            Clic(Vm(), persona);

            Assert.IsTrue(persona.FacturacionElectronica);
            A.CallTo(() => dialogos.ShowConfirmationAnswer(A<string>._, A<string>._, A<bool>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public void CargoPorDefecto_NoPregunta()
        {
            PersonaContactoDTO persona = Persona(1, Constantes.Clientes.PersonasContacto.CARGO_POR_DEFECTO);

            Clic(Vm(), persona);

            Assert.IsTrue(persona.FacturacionElectronica);
            A.CallTo(() => dialogos.ShowConfirmationAnswer(A<string>._, A<string>._, A<bool>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public void SinCargoConocido_ApiAnterior_NoPregunta()
        {
            PersonaContactoDTO persona = Persona(3, null);

            Clic(Vm(), persona);

            Assert.IsTrue(persona.FacturacionElectronica);
            A.CallTo(() => dialogos.ShowConfirmationAnswer(A<string>._, A<string>._, A<bool>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public void AlDesmarcar_NoPregunta()
        {
            PersonaContactoDTO persona = Persona(2, CARGO_AGENCIA);
            persona.FacturacionElectronica = true;

            Clic(Vm(), persona);

            Assert.IsFalse(persona.FacturacionElectronica);
            A.CallTo(() => dialogos.ShowConfirmationAnswer(A<string>._, A<string>._, A<bool>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task AlCargarElCliente_NoPregunta_YLeeElCargo()
        {
            // Lo que manda GET Clientes/GetClienteCrear, con una persona de factura por correo y otra de agencia
            const string json = "{\"Empresa\":\"1\",\"Cliente\":\"15191\",\"Contacto\":\"0\",\"PersonasContacto\":["
                + "{\"Numero\":1,\"Nombre\":\"ANA\",\"FacturacionElectronica\":true,\"Cargo\":22,\"CargoDescripcion\":\"Factura por correo\"},"
                + "{\"Numero\":2,\"Nombre\":\"EVA\",\"FacturacionElectronica\":false,\"Cargo\":26,\"CargoDescripcion\":\"Agencia\"}]}";
            ClienteCrear guardado = JsonConvert.DeserializeObject<ClienteCrear>(json);
            A.CallTo(() => servicio.LeerClienteCrear("1", "15191", "0")).Returns(guardado);
            CrearClienteViewModel vm = Vm();

            vm.AlLlegar(new ParametrosNavegacion { { "empresaParameter", "1" }, { "clienteParameter", "15191" }, { "contactoParameter", "0" } });
            await Task.Delay(300);

            Assert.AreEqual(2, vm.PersonasContacto.Count);
            Assert.AreEqual((short)26, vm.PersonasContacto[1].Cargo);
            Assert.AreEqual("Agencia", vm.PersonasContacto[1].CargoDescripcion);
            Assert.IsTrue(vm.PersonasContacto[0].FacturacionElectronica);
            A.CallTo(() => dialogos.ShowConfirmationAnswer(A<string>._, A<string>._, A<bool>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public void ElCargoNoViajaAlGuardar()
        {
            string json = JsonConvert.SerializeObject(Persona(2, CARGO_AGENCIA, "Agencia"));

            Assert.IsFalse(json.Contains("Cargo"), json);
            StringAssert.Contains(json, "\"FacturacionElectronica\":false");
        }
    }
}

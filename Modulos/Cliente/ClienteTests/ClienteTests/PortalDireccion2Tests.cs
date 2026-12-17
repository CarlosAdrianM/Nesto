using System.Collections.Generic;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Modulos.Cliente;
using Direccion2Cliente = Nesto.Modulos.Cliente.Models.Direccion2Cliente;

namespace ClienteTests
{
    /// <summary>
    /// Sugerencia 1716 (contrato del portal con la API): en un piso, «Portal, bloque o escalera» opcional delante: «PORTAL 2, 1º D» si es solo
    /// un número o una letra, «ESC. B, 1º D» si lleva texto; sin portal, exactamente lo de hoy. Al guardar, el portal viaja dentro de Piso para
    /// que una API que aún no conozca Portal guarde lo mismo.
    /// </summary>
    [TestClass]
    public class PortalDireccion2Tests
    {
        private readonly IServicioNavegacion navegacion = A.Fake<IServicioNavegacion>();
        private readonly IConfiguracion configuracion = A.Fake<IConfiguracion>();
        private readonly IClienteService servicio = A.Fake<IClienteService>();
        private readonly IServicioDialogos dialogos = A.Fake<IServicioDialogos>();

        private CrearClienteViewModel Vm() => new CrearClienteViewModel(navegacion, configuracion, servicio, new WeakReferenceMessenger(), dialogos);

        private static string Piso(string portal, string piso, string puerta)
            => Direccion2Cliente.Componer(Direccion2Cliente.PISO, portal, piso, puerta, null, null, null, null, out _);

        // La API de hoy (sin Portal): lo que compone con lo que le llega (la regla de siempre, sin portal)
        private static string ComoLaApiVieja(IDireccion2Alta enviado)
            => Direccion2Cliente.Componer(enviado.TipoLugar, enviado.Piso, enviado.Puerta, enviado.NumeroLocal, enviado.Rotulo, enviado.NumeroNave,
                enviado.OtroTexto, out _);

        // La API nueva: compone con Portal (que Nesto no manda: va dentro del piso)
        private static string ComoLaApiNueva(IDireccion2Alta enviado)
            => Direccion2Cliente.Componer(enviado.TipoLugar, enviado.Portal, enviado.Piso, enviado.Puerta, enviado.NumeroLocal, enviado.Rotulo,
                enviado.NumeroNave, enviado.OtroTexto, out _);

        // ---------------------------------------------------------------- la regla (los mismos casos que la API)

        [TestMethod]
        public void SoloNumeroOLetra_ConPortalDelante()
        {
            Assert.AreEqual("PORTAL 2, 1º D", Piso("2", "1", "d"));
            Assert.AreEqual("PORTAL B, 1º D", Piso(" b ", "1º", "D"));
            Assert.AreEqual("PORTAL 12, BAJO A", Piso("12", "bajo", "a"));
        }

        [TestMethod]
        public void ConTexto_TalCualEnMayusculas()
        {
            Assert.AreEqual("ESC. B, 1º D", Piso("Esc. B", "1", "D"));
            Assert.AreEqual("BLOQUE 3, 1º D", Piso("Bloque 3", "1", "D"));
            Assert.AreEqual("BQ 3 ESC A, 2º IZDA", Piso("Bq  3 Esc A", "2", "izda"));
            Assert.AreEqual("PORTAL 2, 1º D", Piso("portal 2", "1", "D"), "Si ya pone PORTAL no se repite");
        }

        [TestMethod]
        public void SinPortal_ExactamenteLoDeHoy()
        {
            Assert.AreEqual("1º D", Piso(null, "1", "d"));
            Assert.AreEqual("1º D", Piso("  ", "1", "d"));
            Assert.AreEqual(Direccion2Cliente.Componer("Piso", "1", "d", null, null, null, null, out _), Piso(null, "1", "d"));
            Assert.AreEqual("1º D", Direccion2Cliente.Componer("Piso", "1", "d", null, null, null, null, out _));
        }

        [TestMethod]
        public void ConPortal_SiguenHaciendoFaltaPisoYPuerta()
        {
            Direccion2Cliente.Componer(Direccion2Cliente.PISO, "2", "1", null, null, null, null, null, out string motivo);
            Assert.AreEqual(Direccion2Cliente.MOTIVO_PISO, motivo);
        }

        [TestMethod]
        public void ElPortalSoloCuentaEnUnPiso()
        {
            Assert.AreEqual("CASA", Direccion2Cliente.Componer(Direccion2Cliente.CASA, "2", null, null, null, null, null, null, out _));
        }

        [TestMethod]
        public void Longitud_LaDeHoy()
        {
            string largo = new string('X', 95);
            Assert.IsNull(Direccion2Cliente.Componer(Direccion2Cliente.PISO, largo, "1", "D", null, null, null, null, out string motivo));
            StringAssert.Contains(motivo, "100");
        }

        [TestMethod]
        public void PisoParaLaApi_ConYSinPortal()
        {
            Assert.AreEqual("PORTAL 2, 1º", Direccion2Cliente.PisoParaLaApi("2", "1"));
            Assert.AreEqual("ESC. B, BAJO", Direccion2Cliente.PisoParaLaApi("esc. b", "bajo"));
            Assert.AreEqual("1", Direccion2Cliente.PisoParaLaApi(null, "1"), "Sin portal, el piso tal cual, como siempre");
            Assert.AreEqual("1", Direccion2Cliente.PisoParaLaApi(" ", "1"));
            Assert.IsNull(Direccion2Cliente.PisoParaLaApi("2", null));
        }

        // ---------------------------------------------------------------- el bloque: lo que se ve y lo que viaja

        [TestMethod]
        public void Alta_LoQueViaja_DaLoMismoConLaApiViejaYConLaNueva()
        {
            CrearClienteViewModel vm = Vm();
            BloqueDireccionAlta bloque = vm.DireccionFiscal;
            bloque.TipoLugar = Direccion2Cliente.PISO;
            bloque.Portal = "2";
            bloque.Piso = "1";
            bloque.Puerta = "D";
            Assert.AreEqual("PORTAL 2, 1º D", bloque.Direccion2Compuesta);

            var enviado = new ClienteCrear();
            bloque.RellenarNumeroYQueEs(enviado);

            Assert.AreEqual("Piso", enviado.TipoLugar, "Sigue siendo un piso (no «Otro»)");
            Assert.IsNull(enviado.Portal, "El portal no viaja aparte: va dentro del piso");
            Assert.AreEqual("PORTAL 2, 1º D", ComoLaApiVieja(enviado), "Una API que no conoce Portal no lo pierde");
            Assert.AreEqual("PORTAL 2, 1º D", ComoLaApiNueva(enviado));
            Assert.IsFalse(Newtonsoft.Json.JsonConvert.SerializeObject(enviado).Contains("\"Portal\""), "Ni siquiera null");
        }

        [TestMethod]
        public void Alta_SinPortal_ViajaLoDeSiempre()
        {
            BloqueDireccionAlta bloque = Vm().DireccionFiscal;
            bloque.TipoLugar = Direccion2Cliente.PISO;
            bloque.Piso = "1";
            bloque.Puerta = "D";

            var enviado = new ClienteCrear();
            bloque.RellenarNumeroYQueEs(enviado);

            Assert.AreEqual("1", enviado.Piso);
            Assert.AreEqual("D", enviado.Puerta);
            Assert.AreEqual("1º D", ComoLaApiVieja(enviado));
        }

        [TestMethod]
        public void DireccionDeEntrega_TambienLlevaElPortal()
        {
            CrearClienteViewModel vm = Vm();
            vm.EntregaEnOtraDireccion = true;
            vm.DireccionEntrega.TipoLugar = Direccion2Cliente.PISO;
            vm.DireccionEntrega.Portal = "Esc. B";
            vm.DireccionEntrega.Piso = "3";
            vm.DireccionEntrega.Puerta = "A";

            var enviado = new DireccionEntregaCrear();
            vm.DireccionEntrega.RellenarNumeroYQueEs(enviado);

            Assert.AreEqual("ESC. B, 3º A", vm.DireccionEntrega.Direccion2Compuesta);
            Assert.AreEqual("ESC. B, 3º A", ComoLaApiVieja(enviado));
        }

        [TestMethod]
        public void OtroTipo_NoLlevaElPortal()
        {
            BloqueDireccionAlta bloque = Vm().DireccionFiscal;
            bloque.TipoLugar = Direccion2Cliente.PISO;
            bloque.Portal = "2";
            bloque.TipoLugar = Direccion2Cliente.NAVE;
            bloque.NumeroNave = "4";

            var enviado = new ClienteCrear();
            bloque.RellenarNumeroYQueEs(enviado);

            Assert.IsNull(enviado.Piso);
            Assert.IsNull(enviado.Portal);
            Assert.AreEqual("NAVE 4", bloque.Direccion2Compuesta);
        }

        // ---------------------------------------------------------------- al modificar

        private async Task<CrearClienteViewModel> Modificando(ClienteCrear guardado)
        {
            guardado.PersonasContacto = guardado.PersonasContacto ?? new List<PersonaContactoDTO>();
            A.CallTo(() => servicio.LeerClienteCrear("1", "15191", "0")).Returns(guardado);
            A.CallTo(() => servicio.ModificarCliente(A<ClienteCrear>._)).Returns(new Nesto.Models.Nesto.Models.Clientes { Empresa = "1", Nº_Cliente = "15191", Contacto = "0" });
            CrearClienteViewModel vm = Vm();
            vm.AlLlegar(new ParametrosNavegacion { { "empresaParameter", "1" }, { "clienteParameter", "15191" }, { "contactoParameter", "0" } });
            await Task.Delay(300);
            return vm;
        }

        [TestMethod]
        public async Task Modificar_CargaElPortalDeLaApi_YAlGuardarSaleLaMismaDireccion2()
        {
            CrearClienteViewModel vm = await Modificando(new ClienteCrear
            {
                Empresa = "1", Cliente = "15191", Contacto = "0", Direccion = "CALLE MAYOR, 3",
                TipoLugar = "Piso", Portal = "2", Piso = "1º", Puerta = "D", Direccion2 = "PORTAL 2, 1º D"
            });

            Assert.AreEqual("2", vm.DireccionFiscal.Portal);
            Assert.AreEqual("PORTAL 2, 1º D", vm.DireccionFiscal.Direccion2Compuesta);

            vm.DireccionFiscal.Puerta = "C";
            vm.CrearClienteCommand.Execute(null);
            await Task.Delay(300);

            A.CallTo(() => servicio.ModificarCliente(A<ClienteCrear>.That.Matches(c =>
                c.TipoLugar == "Piso" && c.Portal == null && ComoLaApiVieja(c) == "PORTAL 2, 1º C"))).MustHaveHappened();
        }

        [TestMethod]
        public async Task Modificar_AnadirPortalAUnPisoQueNoLoTenia()
        {
            CrearClienteViewModel vm = await Modificando(new ClienteCrear
            {
                Empresa = "1", Cliente = "15191", Contacto = "0", Direccion = "CALLE MAYOR, 3",
                TipoLugar = "Piso", Piso = "1º", Puerta = "D", Direccion2 = "1º D"
            });
            Assert.IsNull(vm.DireccionFiscal.Portal);

            vm.DireccionFiscal.Portal = "Bloque 3";
            vm.CrearClienteCommand.Execute(null);
            await Task.Delay(300);

            A.CallTo(() => servicio.ModificarCliente(A<ClienteCrear>.That.Matches(c => ComoLaApiNueva(c) == "BLOQUE 3, 1º D"))).MustHaveHappened();
        }

        [TestMethod]
        public void Quitar_TambienVaciaElPortal()
        {
            CrearClienteViewModel vm = Vm();
            vm.EsUnaModificacion = true;
            BloqueDireccionAlta bloque = vm.DireccionFiscal;
            bloque.CargarQueEs(new ClienteCrear { TipoLugar = "Piso", Portal = "2", Piso = "1º", Puerta = "D" }, "PORTAL 2, 1º D", "CALLE MAYOR, 3");

            bloque.QuitarDireccion2Command.Execute(null);

            Assert.IsNull(bloque.Portal);
        }
    }
}

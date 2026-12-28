using ControlesUsuario.Models;
using FakeItEasy;
using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.Cajas.Interfaces;
using Nesto.Modulos.Cajas.Models;
using Nesto.Modulos.Cajas.ViewModels;
using System.IO;
using System.Runtime.CompilerServices;

namespace CajasTests
{
    /// <summary>Carlos 28/12/26: a una ficha anulada no se le apunta ningún cobro, ni a cuenta ni de una deuda. Devolverle dinero, sí.</summary>
    [TestClass]
    public class CajasClienteAnuladoTests
    {
        private readonly IContabilidadService _servicio = A.Fake<IContabilidadService>();
        private readonly IServicioDialogos _dialogos = A.Fake<IServicioDialogos>();
        private readonly IClientesService _clientes = A.Fake<IClientesService>();

        private CajasViewModel Crear(int estado) => new(_servicio, A.Fake<IConfiguracion>(), _dialogos, _clientes, A.Fake<IServicioAutenticacion>())
        {
            ClienteCompletoSeleccionado = new ClienteDTO { cliente = "90001", contacto = "0", estado = estado },
            ClienteSeleccionado = "90001",
            FormaPagoSeleccionada = new FormaPago { formaPago = "TAR" },
            CuentaCobro = new CuentaContableDTO { Cuenta = "57200001" }
        };

        private static List<object> Deuda(decimal importe = 15M) =>
        [
            new ExtractoClienteDTO
            {
                Id = 1, Empresa = "1", Cliente = "90001", Contacto = "0", Documento = "NV1", Efecto = "1", Tipo = "Factura",
                Importe = importe, ImportePendiente = importe, Vencimiento = new DateTime(2026, 12, 28)
            }
        ];

        private void SeHaRechazado()
        {
            A.CallTo(() => _servicio.Contabilizar(A<List<PreContabilidadDTO>>._)).MustNotHaveHappened();
            A.CallTo(() => _dialogos.ShowError(A<string>.That.Contains("90001, contacto 0, está anulado"))).MustHaveHappenedOnceExactly();
        }

        private void SeHaContabilizado() =>
            A.CallTo(() => _servicio.Contabilizar(A<List<PreContabilidadDTO>>._)).MustHaveHappenedOnceExactly();

        [TestMethod]
        public void CobroACuenta_ClienteAnulado_NoLlamaALaApi()
        {
            var sut = Crear(-1);
            sut.SeleccionarDeudasCommand.Execute(new List<object>());
            sut.TotalCobrado = 15M;

            sut.ContabilizarCobroCommand.Execute(null);

            SeHaRechazado();
            Assert.IsFalse(sut.EstaOcupado);
        }

        [TestMethod]
        public void CobroDeUnaDeuda_ClienteAnulado_NoLlamaALaApi()
        {
            var sut = Crear(-1);
            sut.SeleccionarDeudasCommand.Execute(Deuda());
            sut.TotalCobrado = 15M;

            sut.ContabilizarCobroCommand.Execute(null);

            SeHaRechazado();
        }

        [TestMethod]
        public void Cobro_ClienteVivo_SeContabiliza()
        {
            var sut = Crear(0);
            sut.SeleccionarDeudasCommand.Execute(Deuda());
            sut.TotalCobrado = 20M;

            sut.ContabilizarCobroCommand.Execute(null);

            SeHaContabilizado();
        }

        [TestMethod]
        public void Devolucion_ClienteAnulado_SeContabiliza()
        {
            var sut = Crear(-1);
            sut.SeleccionarDeudasCommand.Execute(Deuda(-15M)); // se le devuelve lo que tiene a favor
            sut.TotalCobrado = -15M;

            sut.ContabilizarCobroCommand.Execute(null);

            SeHaContabilizado();
        }

        [TestMethod]
        public void SinCliente_NoSeQuedanLasDeudasDelAnterior_NiSePidenALaApi()
        {
            A.CallTo(() => _clientes.LeerDeudas("90001")).Returns(Task.FromResult(Deuda().Cast<ExtractoClienteDTO>().ToList()));
            var sut = Crear(0);
            Assert.AreEqual(1, sut.ListaDeudas.Count);

            sut.ClienteSeleccionado = null;

            Assert.AreEqual(0, sut.ListaDeudas.Count);
            A.CallTo(() => _clientes.LeerDeudas(null)).MustNotHaveHappened();
        }

        [TestMethod]
        public void LaVistaDeCobros_NoPermiteElegirNulos()
        {
            StringAssert.Contains(File.ReadAllText(RutaVista()), "PermitirClientesNulos=\"False\"");
        }

        private static string RutaVista([CallerFilePath] string estaRuta = "") =>
            Path.Combine(Path.GetDirectoryName(estaRuta)!, "..", "Cajas", "Views", "CobrosCajaView.xaml");
    }
}

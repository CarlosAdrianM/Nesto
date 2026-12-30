using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ControlesUsuario.Dialogs;
using ControlesUsuario.Models;
using ControlesUsuario.Services;
using FakeItEasy;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Models;
using Nesto.Modulos.Cajas.Interfaces;
using Nesto.Modulos.Cajas.Models;
using Nesto.Modulos.Cajas.Models.ReglasContabilizacion;
using Nesto.Modulos.Cajas.ViewModels;
using Nesto.Modulos.Cajas.Views;
using Nesto.Modulos.PedidoCompra;

namespace CajasTests
{
    /// <summary>
    /// Carlos 30/12/26: al encender «Contabilizar apunte» por la regla «Pago a proveedor», el cuadre enseña el extracto de ese proveedor en
    /// el mismo panel que cuando se selecciona a la derecha un apunte de proveedor.
    /// </summary>
    [TestClass]
    public class ExtractoProveedorCuadreTests
    {
        private const int ASIENTO_PROVEEDOR = 500;
        private const int ASIENTO_SIN_PROVEEDOR = 600;

        private IBancosService _bancosService = null!;
        private IServicioExtractoProveedor _servicioExtracto = null!;
        private ISelectorProveedorService _servicioProveedores = null!;
        private IServicioDialogos _dialogos = null!;
        private BancosViewModel _sut = null!;

        [TestInitialize]
        public void Setup()
        {
            _bancosService = A.Fake<IBancosService>();
            _servicioExtracto = A.Fake<IServicioExtractoProveedor>();
            _servicioProveedores = A.Fake<ISelectorProveedorService>();
            _dialogos = A.Fake<IServicioDialogos>();
            A.CallTo(() => _bancosService.LeerProveedorPorNombre(A<string>._)).Returns(Task.FromResult<string>(null!));
            A.CallTo(() => _bancosService.PagoPendienteUnico(A<string>._, A<decimal>._)).Returns(Task.FromResult<ExtractoProveedorDTO>(null!));
            ConProveedor("GRUPO VICTORIA", "801", "Grupo Victoria S.L.");
            ConProveedor("LISAP", "802", "Lisap España");
            A.CallTo(() => _bancosService.LeerExtractoProveedorAsiento("1", ASIENTO_PROVEEDOR)).Returns(Task.FromResult(new List<ExtractoProveedorDTO>
            {
                new() { Proveedor = "900", Nombre = "Proveedor de la derecha", Documento = "D900", Importe = 50m }
            }));
            A.CallTo(() => _bancosService.LeerExtractoProveedorAsiento("1", ASIENTO_SIN_PROVEEDOR)).Returns(Task.FromResult(new List<ExtractoProveedorDTO>()));

            _sut = new BancosViewModel(_bancosService, A.Fake<IContabilidadService>(), A.Fake<IConfiguracion>(), _dialogos,
                A.Fake<IPedidoCompraService>(), A.Fake<IAbridorPedidos>(), A.Fake<IRecursosHumanosService>(), _servicioExtracto, _servicioProveedores);
            var banco = A.Fake<IBancoConciliacion>();
            A.CallTo(() => banco.Banco).Returns(new BancoDTO { Codigo = "TEST01" });
            _sut.BancoSeleccionado = banco;
        }

        private void ConProveedor(string nombreBanco, string numero, string nombre, string empresa = "1")
        {
            A.CallTo(() => _bancosService.LeerProveedorPorNombre(nombreBanco)).Returns(Task.FromResult(numero));
            A.CallTo(() => _bancosService.PagoPendienteUnico(numero, A<decimal>._))
                .Returns(Task.FromResult(new ExtractoProveedorDTO { Id = 1, Proveedor = numero, Empresa = empresa }));
            A.CallTo(() => _servicioExtracto.LeerPendientes(numero, empresa)).Returns(Task.FromResult(Pendientes(numero)));
            A.CallTo(() => _servicioProveedores.CargarProveedor(empresa, numero, string.Empty))
                .Returns(Task.FromResult(new SelectorProveedorModel.ProveedorDTO { Proveedor = numero, Nombre = nombre }));
        }

        private static List<MovimientoExtractoProveedor> Pendientes(string numero) =>
        [
            new() { Id = 1, Proveedor = numero, Documento = "F" + numero, DocumentoProveedor = "FP" + numero, Importe = 100m, ImportePendiente = 100m },
            new() { Id = 2, Proveedor = numero, Documento = "G" + numero, DocumentoProveedor = "GP" + numero, Importe = 200m, ImportePendiente = 80m }
        ];

        private static ApunteBancarioWrapper Pago(string nombreBanco, decimal importe = -100m) => new(new ApunteBancarioDTO
        {
            ConceptoComun = "99",
            ConceptoPropio = "067",
            ImporteMovimiento = importe,
            RegistrosConcepto =
            [
                new RegistroComplementarioConcepto { Concepto = "Referencia" },
                new RegistroComplementarioConcepto { Concepto = "Ordenante Pago" },
                new RegistroComplementarioConcepto { Concepto = nombreBanco }
            ]
        });

        private static ContabilidadWrapper Apunte(int asiento) => new(new ContabilidadDTO { Asiento = asiento, Haber = 50m });

        /// <summary>Lo que hace la rejilla del banco; no espera a que se lea el extracto.</summary>
        private void Banco(ApunteBancarioWrapper apunte)
        {
            _sut.ApunteBancoSeleccionado = apunte;
            _sut.SeleccionarApuntesBancoCommand.Execute(new List<object> { apunte });
            Assert.IsTrue(_sut.EvaluacionReglasContabilizacion.Wait(10000), "La evaluación de reglas no terminó");
        }

        private void BancoYLeer(ApunteBancarioWrapper apunte)
        {
            Banco(apunte);
            Assert.IsTrue(_sut.ExtractoProveedor.LecturaRegla.Wait(10000), "La lectura del extracto no terminó");
        }

        private void Derecha(int asiento)
        {
            ContabilidadWrapper apunte = Apunte(asiento);
            _sut.ApunteContabilidadSeleccionado = apunte;
            _sut.SeleccionarApuntesContabilidadCommand.Execute(new List<object> { apunte });
            Assert.IsTrue(_sut.EvaluacionReglasContabilizacion.Wait(10000));
            Assert.IsTrue(_sut.ExtractoProveedor.LecturaAsiento.Wait(10000));
            Assert.IsTrue(_sut.ExtractoProveedor.LecturaRegla.Wait(10000));
        }

        private string[] Documentos => _sut.ExtractoProveedor.Movimientos.Select(m => m.Documento).ToArray();

        private void SinExtracto()
        {
            Assert.AreEqual(0, _sut.ExtractoProveedor.Movimientos.Count);
            Assert.AreEqual(string.Empty, _sut.ExtractoProveedor.Cabecera);
            Assert.AreEqual(string.Empty, _sut.ExtractoProveedor.Aviso);
        }

        [TestMethod]
        public void ReglaDeProveedor_EnciendeElBotonYEnseñaElExtractoDeEseProveedor()
        {
            BancoYLeer(Pago("GRUPO VICTORIA"));

            Assert.IsTrue(_sut.CanContabilizarApunte());
            CollectionAssert.AreEqual(new[] { "F801", "G801" }, Documentos);
            ExtractoProveedorDTO linea = _sut.ExtractoProveedor.Movimientos[1];
            Assert.AreEqual("Grupo Victoria S.L.", linea.Nombre);
            Assert.AreEqual("GP801", linea.DocumentoProveedor);
            Assert.AreEqual(200m, linea.Importe);
            Assert.AreEqual(80m, linea.ImportePendiente);
            StringAssert.Contains(_sut.ExtractoProveedor.Cabecera, "801 Grupo Victoria S.L.");
        }

        [TestMethod]
        public void ReglaDeProveedor_ElExtractoEsDeLaEmpresaDelEfectoEncontrado()
        {
            ConProveedor("PROVEEDOR DE LA TRES", "803", "Tres", empresa: "3");

            BancoYLeer(Pago("PROVEEDOR DE LA TRES"));

            A.CallTo(() => _servicioExtracto.LeerPendientes("803", "3")).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void CambiarAUnApunteSinRegla_QuitaElExtracto()
        {
            BancoYLeer(Pago("GRUPO VICTORIA"));

            BancoYLeer(Pago("UNO QUE NO ES PROVEEDOR"));

            Assert.IsFalse(_sut.CanContabilizarApunte());
            SinExtracto();
        }

        [TestMethod]
        public void CambiarDeApunteDelBanco_ElExtractoAnteriorSeQuitaSinEsperarALasReglas()
        {
            BancoYLeer(Pago("GRUPO VICTORIA"));
            using var reglas = new ManualResetEventSlim();
            A.CallTo(() => _bancosService.LeerProveedorPorNombre("LENTO")).ReturnsLazily(() => { reglas.Wait(10000); return Task.FromResult(string.Empty); });

            var lento = Pago("LENTO");
            _sut.SeleccionarApuntesBancoCommand.Execute(new List<object> { lento });
            SinExtracto();

            reglas.Set();
            Assert.IsTrue(_sut.EvaluacionReglasContabilizacion.Wait(10000));
        }

        [TestMethod]
        public void MismoProveedorEnOtroApunte_NoSeVuelveALeer()
        {
            BancoYLeer(Pago("GRUPO VICTORIA"));

            BancoYLeer(Pago("GRUPO VICTORIA", -80m));

            CollectionAssert.AreEqual(new[] { "F801", "G801" }, Documentos);
            A.CallTo(() => _servicioExtracto.LeerPendientes("801", "1")).MustHaveHappenedOnceExactly();
            A.CallTo(() => _servicioProveedores.CargarProveedor("1", "801", string.Empty)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void SeleccionarAlgoALaDerechaMientrasSeLee_NoLanzaOtraLectura()
        {
            var lectura = new TaskCompletionSource<List<MovimientoExtractoProveedor>>();
            A.CallTo(() => _servicioExtracto.LeerPendientes("801", "1")).Returns(lectura.Task);
            Banco(Pago("GRUPO VICTORIA"));

            _sut.SeleccionarApuntesContabilidadCommand.Execute(new List<object> { Apunte(ASIENTO_SIN_PROVEEDOR) });
            Assert.IsTrue(_sut.EvaluacionReglasContabilizacion.Wait(10000));
            lectura.SetResult(Pendientes("801"));
            Assert.IsTrue(_sut.ExtractoProveedor.LecturaRegla.Wait(10000));

            CollectionAssert.AreEqual(new[] { "F801", "G801" }, Documentos);
            A.CallTo(() => _servicioExtracto.LeerPendientes("801", "1")).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void RespuestaTardiaDeUnApunteQueYaNoEsElSeleccionado_SeDescarta()
        {
            var tardia = new TaskCompletionSource<List<MovimientoExtractoProveedor>>();
            A.CallTo(() => _servicioExtracto.LeerPendientes("801", "1")).Returns(tardia.Task);
            Banco(Pago("GRUPO VICTORIA"));
            Assert.IsTrue(_sut.CanContabilizarApunte(), "El botón no espera a que se lea el extracto");
            Task lecturaTardia = _sut.ExtractoProveedor.LecturaRegla;

            BancoYLeer(Pago("LISAP"));
            tardia.SetResult(Pendientes("801"));
            Assert.IsTrue(lecturaTardia.Wait(10000));

            CollectionAssert.AreEqual(new[] { "F802", "G802" }, Documentos);
            StringAssert.Contains(_sut.ExtractoProveedor.Cabecera, "802");
        }

        [TestMethod]
        public void RespuestaTardiaDelAsientoAnterior_SeDescarta()
        {
            var tardia = new TaskCompletionSource<List<ExtractoProveedorDTO>>();
            A.CallTo(() => _bancosService.LeerExtractoProveedorAsiento("1", 501)).Returns(tardia.Task);
            _sut.ApunteContabilidadSeleccionado = Apunte(501);
            Task lecturaTardia = _sut.ExtractoProveedor.LecturaAsiento;

            Derecha(ASIENTO_PROVEEDOR);
            tardia.SetResult([new() { Proveedor = "1", Documento = "VIEJO" }]);
            Assert.IsTrue(lecturaTardia.Wait(10000));

            CollectionAssert.AreEqual(new[] { "D900" }, Documentos);
        }

        [TestMethod]
        public void FalloDeLectura_AvisaEnElPanelSinVentanaYElBotonSigueVivo()
        {
            A.CallTo(() => _servicioExtracto.LeerPendientes("801", "1")).ThrowsAsync(new Exception("la API no responde")).Once();

            BancoYLeer(Pago("GRUPO VICTORIA"));

            StringAssert.Contains(_sut.ExtractoProveedor.Aviso, "la API no responde");
            StringAssert.Contains(_sut.ExtractoProveedor.Cabecera, "801");
            Assert.AreEqual(0, _sut.ExtractoProveedor.Movimientos.Count);
            Assert.IsTrue(_sut.CanContabilizarApunte());
            A.CallTo(_dialogos).MustNotHaveHappened();

            // Un fallo no se da por leído: el siguiente apunte del mismo proveedor lo vuelve a intentar
            BancoYLeer(Pago("GRUPO VICTORIA", -80m));
            Assert.AreEqual(string.Empty, _sut.ExtractoProveedor.Aviso);
            CollectionAssert.AreEqual(new[] { "F801", "G801" }, Documentos);
        }

        [TestMethod]
        public void SinPoderLeerElNombre_ElExtractoSaleConElNumero()
        {
            A.CallTo(() => _servicioProveedores.CargarProveedor("1", "801", string.Empty)).ThrowsAsync(new Exception("sin nombre"));

            BancoYLeer(Pago("GRUPO VICTORIA"));

            Assert.AreEqual(2, _sut.ExtractoProveedor.Movimientos.Count);
            StringAssert.Contains(_sut.ExtractoProveedor.Cabecera, "proveedor 801:");
        }

        [TestMethod]
        public void FalloAlLeerElAsientoDeLaDerecha_AvisaEnElPanel()
        {
            A.CallTo(() => _bancosService.LeerExtractoProveedorAsiento("1", 700)).ThrowsAsync(new Exception("la API no responde"));

            Derecha(700);

            StringAssert.Contains(_sut.ExtractoProveedor.Aviso, "asiento 700");
            A.CallTo(_dialogos).MustNotHaveHappened();
        }

        [TestMethod]
        public void SeleccionarALaDerechaUnApunteDeProveedor_MandaSobreLaRegla()
        {
            BancoYLeer(Pago("GRUPO VICTORIA"));

            Derecha(ASIENTO_PROVEEDOR); // vuelve a evaluar las reglas, y la de proveedor sigue valiendo

            Assert.IsTrue(_sut.CanContabilizarApunte());
            CollectionAssert.AreEqual(new[] { "D900" }, Documentos);
            StringAssert.Contains(_sut.ExtractoProveedor.Cabecera, "900 Proveedor de la derecha");
        }

        [TestMethod]
        public void SeleccionarALaDerechaUnApunteSinProveedor_SigueElDeLaRegla()
        {
            BancoYLeer(Pago("GRUPO VICTORIA"));

            Derecha(ASIENTO_SIN_PROVEEDOR);

            CollectionAssert.AreEqual(new[] { "F801", "G801" }, Documentos);
            A.CallTo(() => _servicioExtracto.LeerPendientes("801", "1")).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void CambiarElApunteDelBancoDespuesDeElegirALaDerecha_MandaElDelBancoYSinReglaVuelveElDeLaDerecha()
        {
            Derecha(ASIENTO_PROVEEDOR);

            BancoYLeer(Pago("GRUPO VICTORIA"));
            CollectionAssert.AreEqual(new[] { "F801", "G801" }, Documentos);

            BancoYLeer(Pago("UNO QUE NO ES PROVEEDOR"));
            CollectionAssert.AreEqual(new[] { "D900" }, Documentos);
            A.CallTo(() => _bancosService.LeerExtractoProveedorAsiento("1", ASIENTO_PROVEEDOR)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void ReglaPagoProveedor_SinProveedorOSinEfecto_NoDiceNinguno()
        {
            var regla = new ReglaPagoProveedor(_bancosService);

            Assert.IsFalse(regla.EsContabilizable([Pago("NADIE").Model], [], out ProveedorDeRegla? nadie));
            Assert.IsNull(nadie);

            A.CallTo(() => _bancosService.PagoPendienteUnico("801", -7m)).Returns(Task.FromResult<ExtractoProveedorDTO>(null!));
            Assert.IsFalse(regla.EsContabilizable([Pago("GRUPO VICTORIA", -7m).Model], [], out ProveedorDeRegla? sinEfecto));
            Assert.IsNull(sinEfecto);
        }

        [TestMethod]
        public void BancosView_ElPanelEnseñaLaCabeceraYLasLineas_YSinExtractoNoOcupaNada()
        {
            BancoYLeer(Pago("GRUPO VICTORIA"));
            Exception? error = null;
            var hilo = new Thread(() =>
            {
                try
                {
                    var vista = new BancosView(_sut);
                    TextBlock cabecera = Pintar(vista).OfType<TextBlock>().Single(t => t.Text == _sut.ExtractoProveedor.Cabecera);
                    var panel = (StackPanel)VisualTreeHelper.GetParent(cabecera);
                    Assert.IsTrue(panel.ActualHeight > 0);
                    DataGrid rejilla = panel.Children.OfType<DataGrid>().Single();
                    Assert.AreEqual(Visibility.Visible, rejilla.Visibility);
                    Assert.AreEqual(2, rejilla.Items.Count);
                    string[] celdas = Descendientes(rejilla).OfType<TextBlock>().Select(t => t.Text).ToArray();
                    CollectionAssert.Contains(celdas, "FP801");
                    CollectionAssert.Contains(celdas, 80m.ToString("N2", System.Globalization.CultureInfo.GetCultureInfo("en-US")));

                    _sut.ExtractoProveedor.CambiarSeleccionBanco();
                    Pintar(vista);
                    Assert.AreEqual(0, panel.ActualHeight);
                }
                catch (Exception ex)
                {
                    error = ex;
                }
            });
            hilo.SetApartmentState(ApartmentState.STA);
            hilo.Start();
            Assert.IsTrue(hilo.Join(60000));
            Assert.IsNull(error, error?.ToString());
        }

        private static List<DependencyObject> Pintar(FrameworkElement vista)
        {
            vista.Measure(new Size(1600, 900));
            vista.Arrange(new Rect(0, 0, 1600, 900));
            vista.UpdateLayout();
            vista.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);
            vista.UpdateLayout();
            return Descendientes(vista).ToList();
        }

        private static IEnumerable<DependencyObject> Descendientes(DependencyObject raiz)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(raiz); i++)
            {
                DependencyObject hijo = VisualTreeHelper.GetChild(raiz, i);
                yield return hijo;
                foreach (DependencyObject nieto in Descendientes(hijo))
                {
                    yield return nieto;
                }
            }
        }
    }
}

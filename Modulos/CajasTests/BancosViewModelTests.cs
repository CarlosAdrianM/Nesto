using System.Collections.Generic;
using ControlesUsuario.Dialogs;
using ControlesUsuario.Services;
using FakeItEasy;
using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.Cajas.Interfaces;
using Nesto.Modulos.Cajas.Models;
using Nesto.Modulos.Cajas.ViewModels;
using Nesto.Modulos.PedidoCompra;
using CommunityToolkit.Mvvm.Input;
using System.Collections.ObjectModel;

namespace CajasTests
{
    [TestClass]
    public class BancosViewModelTests
    {
        // Nesto#382: regularizar con cuenta introducida a mano fallaba con "gasto sin centro de
        // coste, delegación o departamento" porque reutilizaba la línea del banco (57x, sin
        // imputación). La línea manual debe nacer imputada a la delegación del usuario + defaults.
        [TestMethod]
        public void CrearApunteRegularizacionManual_LlevaDelegacionYCentroCosteYDepartamento()
        {
            ContabilidadDTO apunte = BancosViewModel.CrearApunteRegularizacionManual("62900000", "ALG");

            Assert.AreEqual("62900000", apunte.Cuenta);
            Assert.AreEqual("ALG", apunte.Delegacion);
            Assert.IsFalse(string.IsNullOrWhiteSpace(apunte.CentroCoste), "Sin centro de coste el trigger de contabilidad rechaza el gasto");
            Assert.IsFalse(string.IsNullOrWhiteSpace(apunte.Departamento));
        }

        [TestMethod]
        public void CrearApunteRegularizacionManual_SinDelegacionDelUsuario_SigueImputadoPorLosDefaults()
        {
            // Usuario sin parámetro DelegaciónDefecto: el trigger exige AL MENOS uno de los tres
            ContabilidadDTO apunte = BancosViewModel.CrearApunteRegularizacionManual("62900000", null);

            Assert.IsNull(apunte.Delegacion);
            Assert.IsFalse(string.IsNullOrWhiteSpace(apunte.CentroCoste));
            Assert.IsFalse(string.IsNullOrWhiteSpace(apunte.Departamento));
        }

        [TestMethod]
        public void AsegurarImputacion_LineaSinImputacion_LaCompleta()
        {
            // Red de seguridad para las ramas 6xx/7xx: una línea heredada sin imputación se completa
            ContabilidadDTO apunte = new() { Cuenta = "70000000" };

            BancosViewModel.AsegurarImputacion(apunte, "ALG");

            Assert.AreEqual("ALG", apunte.Delegacion);
            Assert.IsFalse(string.IsNullOrWhiteSpace(apunte.CentroCoste));
        }

        [TestMethod]
        public void AsegurarImputacion_LineaYaImputada_NoLaToca()
        {
            // Una línea de gasto real conserva su imputación original (no se pisa con la del usuario)
            ContabilidadDTO apunte = new() { Cuenta = "62900000", CentroCoste = "CC1" };

            BancosViewModel.AsegurarImputacion(apunte, "ALG");

            Assert.AreEqual("CC1", apunte.CentroCoste);
            Assert.IsNull(apunte.Delegacion);
            Assert.IsNull(apunte.Departamento);
        }

        // Nesto#408: el botón "Contabilizar apunte" debe quedar desactivado mientras dura la
        // contabilización (sin el candado, un doble clic lanzaba una segunda contabilización
        // del mismo apunte). El candado cubre también Regularizar diferencia.
        [TestMethod]
        public void CanContabilizarApunte_MientrasContabiliza_DevuelveFalse()
        {
            var _bancosService = A.Fake<IBancosService>();
            var _contabilidadService = A.Fake<IContabilidadService>();
            var _configuracion = A.Fake<IConfiguracion>();
            var _dialogService = A.Fake<IServicioDialogos>();
            var _pedidoCompraService = A.Fake<IPedidoCompraService>();
            var _abridorPedidos = A.Fake<IAbridorPedidos>();
            var _recursosHumanosService = A.Fake<IRecursosHumanosService>();
            var sut = new BancosViewModel(_bancosService, _contabilidadService, _configuracion, _dialogService, _pedidoCompraService, _abridorPedidos, _recursosHumanosService, A.Fake<IServicioExtractoProveedor>(), A.Fake<ISelectorProveedorService>());

            // Selección válida (regla Stripe, comisión estándar exacta): sin candado el botón se activa
            decimal comision = Math.Round((39.95m * 0.015m) + 0.25m, 2, MidpointRounding.AwayFromZero);
            var apunteBanco = new ApunteBancarioDTO
            {
                ConceptoComun = "02",
                ConceptoPropio = "032",
                RegistrosConcepto = [new RegistroComplementarioConcepto { Concepto = "STRIPE" }],
                ImporteMovimiento = 39.95m - comision
            };
            sut.ApuntesBancoSeleccionados = new[] { new ApunteBancarioWrapper(apunteBanco) };
            sut.ApuntesContabilidadSeleccionados = new[] { new ContabilidadWrapper(new ContabilidadDTO { Debe = 39.95m }) };
            // Nesto#498: las reglas se evalúan en segundo plano al cambiar la selección
            Assert.IsTrue(sut.EvaluacionReglasContabilizacion.Wait(10000));

            Assert.IsTrue(sut.CanContabilizarApunte(), "Control positivo: la selección es contabilizable");
            Assert.AreEqual("Stripe", sut.TextoBotonContabilizar, "El texto del botón es el nombre de la regla");

            sut.EstaContabilizando = true;
            Assert.IsFalse(sut.CanContabilizarApunte(), "Mientras contabiliza, el botón debe quedar gris");

            sut.EstaContabilizando = false;
            Assert.IsTrue(sut.CanContabilizarApunte(), "Al terminar, vuelve a activarse");
        }

        // 16/09/26 (Carlos): el botón «Regularizar diferencia» no se activaba al seleccionar los apuntes.
        // Al seleccionar, el VM avisaba al botón ANTES de recalcular el saldo del punteo, y el recálculo
        // solo avisaba a «Puntear»: el botón se quedaba con la evaluación de la selección anterior.
        [TestMethod]
        public void RegularizarDiferencia_ElUltimoAvisoAlBotonLlegaConElDescuadreYaRecalculado()
        {
            var sut = new BancosViewModel(A.Fake<IBancosService>(), A.Fake<IContabilidadService>(), A.Fake<IConfiguracion>(),
                A.Fake<IServicioDialogos>(), A.Fake<IPedidoCompraService>(), A.Fake<IAbridorPedidos>(), A.Fake<IRecursosHumanosService>(), A.Fake<IServicioExtractoProveedor>(), A.Fake<ISelectorProveedorService>());
            bool? canEnElUltimoAviso = null;
            sut.RegularizarDiferenciaCommand.CanExecuteChanged += (s, e) => canEnElUltimoAviso = sut.RegularizarDiferenciaCommand.CanExecute(null);

            // Banco 100,20 y contabilidad 100,00: descuadre de 0,20, regularizable
            sut.SeleccionarApuntesBancoCommand.Execute(new List<object> { new ApunteBancarioWrapper(new ApunteBancarioDTO { ImporteMovimiento = 100.20m }) });
            sut.SeleccionarApuntesContabilidadCommand.Execute(new List<object> { new ContabilidadWrapper(new ContabilidadDTO { Debe = 100m }) });

            Assert.IsTrue(sut.RegularizarDiferenciaCommand.CanExecute(null), "Control: con 0,20 de descuadre se puede regularizar");
            Assert.AreEqual(true, canEnElUltimoAviso, "El botón tiene que recibir el aviso DESPUÉS de recalcular el descuadre, si no se queda gris");
        }

        [TestMethod]
        public void BancosViewModel_DescuadreSaldoInicial_MuestraLaDiferenciaEntreElSaldoInicialDelBancoYElDeLaCaja()
        {
            var _bancosService = A.Fake<IBancosService>();
            var _contabilidadService = A.Fake<IContabilidadService>();
            var _configuracion = A.Fake<IConfiguracion>();
            var _dialogService = A.Fake<IServicioDialogos>();
            var _pedidoCompraService = A.Fake<IPedidoCompraService>();
            var _abridorPedidos = A.Fake<IAbridorPedidos>();
            var _recursosHumanosService = A.Fake<IRecursosHumanosService>();
            var sut = new BancosViewModel(_bancosService, _contabilidadService, _configuracion, _dialogService, _pedidoCompraService, _abridorPedidos, _recursosHumanosService, A.Fake<IServicioExtractoProveedor>(), A.Fake<ISelectorProveedorService>());
            
            sut.ContenidoCuaderno43 = new ContenidoCuaderno43()
            {
                Cabecera = new RegistroCabeceraCuenta
                {
                    ClaveDebeOHaber = "2",
                    ImporteSaldoInicial = 10M
                }
            };
            sut.SaldoInicialContabilidad = 9M;

            Assert.AreEqual(1, sut.DescuadreSaldoInicial);
        }

        [TestMethod]
        public void BancosViewModel_DescuadreSaldoFinal_MuestraLaDiferenciaEntreElSaldoFinalDelBancoYElDeLaCaja()
        {
            var _bancosService = A.Fake<IBancosService>();
            var _contabilidadService = A.Fake<IContabilidadService>();
            var _configuracion = A.Fake<IConfiguracion>();
            var _dialogService = A.Fake<IServicioDialogos>();
            var _pedidoCompraService = A.Fake<IPedidoCompraService>();
            var _abridorPedidos = A.Fake<IAbridorPedidos>();
            var _recursosHumanosService = A.Fake<IRecursosHumanosService>();
            var sut = new BancosViewModel(_bancosService, _contabilidadService, _configuracion, _dialogService, _pedidoCompraService, _abridorPedidos, _recursosHumanosService, A.Fake<IServicioExtractoProveedor>(), A.Fake<ISelectorProveedorService>());

            sut.ContenidoCuaderno43 = new ContenidoCuaderno43()
            {
                FinalCuenta = new RegistroFinalCuenta
                {
                    CodigoSaldoFinal = "2",
                    SaldoFinal = 10M
                }
            };
            sut.SaldoInicialContabilidad = 8M;
            sut.ApuntesContabilidad = new ObservableCollection<ContabilidadWrapper> { new ContabilidadWrapper(new ContabilidadDTO() { Debe = 1M }) };

            Assert.AreEqual(1, sut.DescuadreSaldoFinal);
        }

        [TestMethod]
        public void BancosViewModel_DescuadrePunteados_CalculaLaDiferenciaEntreLoSeleccionadoEnLaContabilidadYEnElBanco()
        {
            var _bancosService = A.Fake<IBancosService>();
            var _contabilidadService = A.Fake<IContabilidadService>();
            var _configuracion = A.Fake<IConfiguracion>();
            var _dialogService = A.Fake<IServicioDialogos>();
            var _pedidoCompraService = A.Fake<IPedidoCompraService>();
            var _abridorPedidos = A.Fake<IAbridorPedidos>();
            var _recursosHumanosService = A.Fake<IRecursosHumanosService>();
            var sut = new BancosViewModel(_bancosService, _contabilidadService, _configuracion, _dialogService, _pedidoCompraService, _abridorPedidos, _recursosHumanosService, A.Fake<IServicioExtractoProveedor>(), A.Fake<ISelectorProveedorService>());

            IList<ApunteBancarioWrapper> apuntesBancoSeleccionados = new List<ApunteBancarioWrapper> {
                new ApunteBancarioWrapper(
                    new ApunteBancarioDTO()
                    {
                        ImporteMovimiento = 100
                    }
                )
            };
            IList<ContabilidadWrapper> apuntesContabilidadSeleccionados = new List<ContabilidadWrapper>
            {
                new ContabilidadWrapper(
                    new ContabilidadDTO()
                    {
                        Debe = 70
                    }
                )
            };

            sut.SeleccionarApuntesBancoCommand.Execute(apuntesBancoSeleccionados);
            sut.SeleccionarApuntesContabilidadCommand.Execute(apuntesContabilidadSeleccionados);

            Assert.AreEqual(30, sut.DescuadrePunteo);
        }

        [TestMethod]
        public void BancosViewModel_DescuadrePunteados_CalculaLaDiferenciaEntreLoSeleccionadoEnLaContabilidadYEnElBancoPeroSoloTieneEnCuentaLoNoPunteado()
        {
            var _bancosService = A.Fake<IBancosService>();
            var _contabilidadService = A.Fake<IContabilidadService>();
            var _configuracion = A.Fake<IConfiguracion>();
            var _dialogService = A.Fake<IServicioDialogos>();
            var _pedidoCompraService = A.Fake<IPedidoCompraService>();
            var _abridorPedidos = A.Fake<IAbridorPedidos>();
            var _recursosHumanosService = A.Fake<IRecursosHumanosService>();
            var sut = new BancosViewModel(_bancosService, _contabilidadService, _configuracion, _dialogService, _pedidoCompraService, _abridorPedidos, _recursosHumanosService, A.Fake<IServicioExtractoProveedor>(), A.Fake<ISelectorProveedorService>());

            IList<ApunteBancarioWrapper> apuntesBancoSeleccionados = new List<ApunteBancarioWrapper> {
                new ApunteBancarioWrapper(
                    new ApunteBancarioDTO()
                    {
                        ImporteMovimiento = 100
                    }
                ),
                new ApunteBancarioWrapper(
                    new ApunteBancarioDTO()
                    {
                        ImporteMovimiento = 10,
                        EstadoPunteo = EstadoPunteo.CompletamentePunteado
                    }
                )
            };
            IList<ContabilidadWrapper> apuntesContabilidadSeleccionados = new List<ContabilidadWrapper>
            {
                new ContabilidadWrapper(
                    new ContabilidadDTO()
                    {
                        Debe = 70, 
                        EstadoPunteo = EstadoPunteo.CompletamentePunteado
                    }
                )
            };

            sut.SeleccionarApuntesBancoCommand.Execute(apuntesBancoSeleccionados);
            sut.SeleccionarApuntesContabilidadCommand.Execute(apuntesContabilidadSeleccionados);

            Assert.AreEqual(100, sut.DescuadrePunteo);
        }

        [TestMethod]
        public void BancosViewModel_PuntearApuntes_DespuesDePuntearAmbosMovimientosQuedanEnEstadoCompletamentePunteados()
        {
            //Assert
            var _bancosService = A.Fake<IBancosService>();
            var _contabilidadService = A.Fake<IContabilidadService>();
            var _configuracion = A.Fake<IConfiguracion>();
            var _dialogService = A.Fake<IServicioDialogos>();
            var _pedidoCompraService = A.Fake<IPedidoCompraService>();
            var _abridorPedidos = A.Fake<IAbridorPedidos>();
            A.CallTo(() => _bancosService.CrearPunteo(1, 2, 100, "*", null)).Returns(3);
            var _recursosHumanosService = A.Fake<IRecursosHumanosService>();
            var sut = new BancosViewModel(_bancosService, _contabilidadService, _configuracion, _dialogService, _pedidoCompraService, _abridorPedidos, _recursosHumanosService, A.Fake<IServicioExtractoProveedor>(), A.Fake<ISelectorProveedorService>());

            var apunteBanco = new ApunteBancarioDTO()
            {
                Id = 1,
                ImporteMovimiento = 100
            };
            var apunteContabilidad = new ContabilidadDTO()
            {
                Id = 2,
                Debe = 100
            };

            sut.ApuntesBanco = new ObservableCollection<ApunteBancarioWrapper>
            {
                new ApunteBancarioWrapper(apunteBanco)
            };
            sut.ApuntesContabilidad = new ObservableCollection<ContabilidadWrapper>
            {
                new ContabilidadWrapper(apunteContabilidad)
            };
            sut.ApuntesBancoSeleccionados = sut.ApuntesBanco.ToList();
            sut.ApuntesContabilidadSeleccionados = sut.ApuntesContabilidad.ToList();

            // Act
            sut.PuntearApuntesCommand.Execute(null);

            // Arrange
            Assert.AreEqual(EstadoPunteo.CompletamentePunteado, sut.ApuntesBanco.Single().EstadoPunteo);
            Assert.AreEqual(EstadoPunteo.CompletamentePunteado, sut.ApuntesContabilidad.Single().EstadoPunteo);
        }

        [TestMethod]
        public void BancosViewModel_PuntearApuntes_SiHayDosApuntesDelMismoTipoQuedanConElMismoGrupo()
        {
            //Assert
            var _bancosService = A.Fake<IBancosService>();
            var _contabilidadService = A.Fake<IContabilidadService>();
            var _configuracion = A.Fake<IConfiguracion>();
            var _dialogService = A.Fake<IServicioDialogos>();
            var _pedidoCompraService = A.Fake<IPedidoCompraService>();
            A.CallTo(() => _bancosService.CrearPunteo(null, 1, 100, "*", 1)).Returns(3);
            A.CallTo(() => _bancosService.CrearPunteo(null, 2, 100, "*", 1)).Returns(4);
            var _abridorPedidos = A.Fake<IAbridorPedidos>();
            var _recursosHumanosService = A.Fake<IRecursosHumanosService>();
            var sut = new BancosViewModel(_bancosService, _contabilidadService, _configuracion, _dialogService, _pedidoCompraService, _abridorPedidos, _recursosHumanosService, A.Fake<IServicioExtractoProveedor>(), A.Fake<ISelectorProveedorService>());

            var apunteContabilidad1 = new ContabilidadDTO()
            {
                Id = 1,
                Debe = 100
            };
            var apunteContabilidad2 = new ContabilidadDTO()
            {
                Id = 2,
                Haber = 100
            };
            sut.ApuntesBanco = new ObservableCollection<ApunteBancarioWrapper>();
            sut.ApuntesContabilidad = new ObservableCollection<ContabilidadWrapper>
            {
                new ContabilidadWrapper(apunteContabilidad1),
                new ContabilidadWrapper(apunteContabilidad2)
            };
            sut.ApuntesBancoSeleccionados = sut.ApuntesBanco.ToList();
            sut.ApuntesContabilidadSeleccionados = sut.ApuntesContabilidad.ToList();

            // Act
            sut.PuntearApuntesCommand.Execute(null);

            // Arrange
            A.CallTo(() => _bancosService.CrearPunteo(null, 1, 100, "*", 1)).MustHaveHappenedOnceExactly();
            A.CallTo(() => _bancosService.CrearPunteo(null, 2, -100, "*", 1)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void BancosViewModel_PuntearApuntes_SiHayTresApuntesDelMismoTipoCogenElGrupoDelMovimientoDeMayorImporte()
        {
            //Assert
            var _bancosService = A.Fake<IBancosService>();
            var _contabilidadService = A.Fake<IContabilidadService>();
            var _configuracion = A.Fake<IConfiguracion>();
            var _dialogService = A.Fake<IServicioDialogos>();
            var _pedidoCompraService = A.Fake<IPedidoCompraService>();
            A.CallTo(() => _bancosService.CrearPunteo(null, 1, 100, "*", 2)).Returns(3);
            A.CallTo(() => _bancosService.CrearPunteo(null, 2, 250, "*", 2)).Returns(4);
            A.CallTo(() => _bancosService.CrearPunteo(null, 3, 150, "*", 2)).Returns(5);
            var _abridorPedidos = A.Fake<IAbridorPedidos>();
            var _recursosHumanosService = A.Fake<IRecursosHumanosService>();
            var sut = new BancosViewModel(_bancosService, _contabilidadService, _configuracion, _dialogService, _pedidoCompraService, _abridorPedidos, _recursosHumanosService, A.Fake<IServicioExtractoProveedor>(), A.Fake<ISelectorProveedorService>());

            var apunteContabilidad1 = new ContabilidadDTO()
            {
                Id = 1,
                Haber = 100
            };
            var apunteContabilidad2 = new ContabilidadDTO()
            {
                Id = 2,
                Debe = 250
            };
            var apunteContabilidad3 = new ContabilidadDTO()
            {
                Id = 3,
                Haber = 150
            };
            sut.ApuntesBanco = new ObservableCollection<ApunteBancarioWrapper>();
            sut.ApuntesContabilidad = new ObservableCollection<ContabilidadWrapper>
            {
                new ContabilidadWrapper(apunteContabilidad1),
                new ContabilidadWrapper(apunteContabilidad2),
                new ContabilidadWrapper(apunteContabilidad3)
            };
            sut.ApuntesBancoSeleccionados = sut.ApuntesBanco.ToList();
            sut.ApuntesContabilidadSeleccionados = sut.ApuntesContabilidad.ToList();

            // Act
            sut.PuntearApuntesCommand.Execute(null);

            // Arrange
            A.CallTo(() => _bancosService.CrearPunteo(null, 1, -100, "*", 2)).MustHaveHappenedOnceExactly();
            A.CallTo(() => _bancosService.CrearPunteo(null, 2, 250, "*", 2)).MustHaveHappenedOnceExactly();
            A.CallTo(() => _bancosService.CrearPunteo(null, 3, -150, "*", 2)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void BancosViewModel_PuntearApuntes_SiHayTresApuntesHaceDosLlamadasAlServicio()
        {
            //Assert
            var _bancosService = A.Fake<IBancosService>();
            var _contabilidadService = A.Fake<IContabilidadService>();
            var _configuracion = A.Fake<IConfiguracion>();
            var _dialogService = A.Fake<IServicioDialogos>();
            var _pedidoCompraService = A.Fake<IPedidoCompraService>();
            A.CallTo(() => _bancosService.CrearPunteo(1, 2, 70, "*", null)).Returns(4);
            A.CallTo(() => _bancosService.CrearPunteo(1, 3, 30, "*", null)).Returns(5);
            var _abridorPedidos = A.Fake<IAbridorPedidos>();
            var _recursosHumanosService = A.Fake<IRecursosHumanosService>();
            var sut = new BancosViewModel(_bancosService, _contabilidadService, _configuracion, _dialogService, _pedidoCompraService, _abridorPedidos, _recursosHumanosService, A.Fake<IServicioExtractoProveedor>(), A.Fake<ISelectorProveedorService>());

            var apunteBanco = new ApunteBancarioDTO()
            {
                Id = 1,
                ImporteMovimiento = 100
            };
            var apunteContabilidad = new ContabilidadDTO()
            {
                Id = 2,
                Debe = 70
            };

            var apunteContabilidad2 = new ContabilidadDTO()
            {
                Id = 3,
                Debe = 30
            };

            sut.ApuntesBanco = new ObservableCollection<ApunteBancarioWrapper>
            {
                new ApunteBancarioWrapper(apunteBanco)
            };
            sut.ApuntesContabilidad = new ObservableCollection<ContabilidadWrapper>
            {
                new ContabilidadWrapper(apunteContabilidad),
                new ContabilidadWrapper(apunteContabilidad2)
            };
            sut.ApuntesBancoSeleccionados = sut.ApuntesBanco.ToList();
            sut.ApuntesContabilidadSeleccionados = sut.ApuntesContabilidad.ToList();

            // Act
            sut.PuntearApuntesCommand.Execute(null);

            // Arrange
            A.CallTo(() => _bancosService.CrearPunteo(1, 2, 70, "*", null)).MustHaveHappenedOnceExactly();
            A.CallTo(() => _bancosService.CrearPunteo(1, 3, 30, "*", null)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void BancosViewModel_PuntearApuntes_SiHayTresApuntesNegativosHaceDosLlamadasAlServicio()
        {
            //Assert
            var _bancosService = A.Fake<IBancosService>();
            var _contabilidadService = A.Fake<IContabilidadService>();
            var _configuracion = A.Fake<IConfiguracion>();
            var _dialogService = A.Fake<IServicioDialogos>();
            var _pedidoCompraService = A.Fake<IPedidoCompraService>();
            A.CallTo(() => _bancosService.CrearPunteo(1, 2, -70, "*", null)).Returns(4);
            A.CallTo(() => _bancosService.CrearPunteo(1, 3, -30, "*", null)).Returns(5);
            var _abridorPedidos = A.Fake<IAbridorPedidos>();
            var _recursosHumanosService = A.Fake<IRecursosHumanosService>();
            var sut = new BancosViewModel(_bancosService, _contabilidadService, _configuracion, _dialogService, _pedidoCompraService, _abridorPedidos, _recursosHumanosService, A.Fake<IServicioExtractoProveedor>(), A.Fake<ISelectorProveedorService>());

            var apunteBanco = new ApunteBancarioDTO()
            {
                Id = 1,
                ImporteMovimiento = -100
            };
            var apunteContabilidad = new ContabilidadDTO()
            {
                Id = 2,
                Debe = -70
            };

            var apunteContabilidad2 = new ContabilidadDTO()
            {
                Id = 3,
                Debe = -30
            };

            sut.ApuntesBanco = new ObservableCollection<ApunteBancarioWrapper>
            {
                new ApunteBancarioWrapper(apunteBanco)
            };
            sut.ApuntesContabilidad = new ObservableCollection<ContabilidadWrapper>
            {
                new ContabilidadWrapper(apunteContabilidad),
                new ContabilidadWrapper(apunteContabilidad2)
            };
            sut.ApuntesBancoSeleccionados = sut.ApuntesBanco.ToList();
            sut.ApuntesContabilidadSeleccionados = sut.ApuntesContabilidad.ToList();

            // Act
            sut.PuntearApuntesCommand.Execute(null);

            // Arrange
            A.CallTo(() => _bancosService.CrearPunteo(1, 2, -70, "*", null)).MustHaveHappenedOnceExactly();
            A.CallTo(() => _bancosService.CrearPunteo(1, 3, -30, "*", null)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void BancosViewModel_PuntearApuntes_SiHayTresApuntesPositivosYNegativosHaceDosLlamadasAlServicio()
        {
            //Assert
            var _bancosService = A.Fake<IBancosService>();
            var _contabilidadService = A.Fake<IContabilidadService>();
            var _configuracion = A.Fake<IConfiguracion>();
            var _dialogService = A.Fake<IServicioDialogos>();
            var _pedidoCompraService = A.Fake<IPedidoCompraService>();
            A.CallTo(() => _bancosService.CrearPunteo(1, 2, -170, "*", null)).Returns(4);
            A.CallTo(() => _bancosService.CrearPunteo(1, 3, 70, "*", null)).Returns(5);
            var _abridorPedidos = A.Fake<IAbridorPedidos>();
            var _recursosHumanosService = A.Fake<IRecursosHumanosService>();
            var sut = new BancosViewModel(_bancosService, _contabilidadService, _configuracion, _dialogService, _pedidoCompraService, _abridorPedidos, _recursosHumanosService, A.Fake<IServicioExtractoProveedor>(), A.Fake<ISelectorProveedorService>());

            var apunteBanco = new ApunteBancarioDTO()
            {
                Id = 1,
                ImporteMovimiento = -100
            };
            var apunteContabilidad = new ContabilidadDTO()
            {
                Id = 2,
                Debe = -170
            };

            var apunteContabilidad2 = new ContabilidadDTO()
            {
                Id = 3,
                Debe = 70
            };

            sut.ApuntesBanco = new ObservableCollection<ApunteBancarioWrapper>
            {
                new ApunteBancarioWrapper(apunteBanco)
            };
            sut.ApuntesContabilidad = new ObservableCollection<ContabilidadWrapper>
            {
                new ContabilidadWrapper(apunteContabilidad),
                new ContabilidadWrapper(apunteContabilidad2)
            };
            sut.ApuntesBancoSeleccionados = sut.ApuntesBanco.ToList();
            sut.ApuntesContabilidadSeleccionados = sut.ApuntesContabilidad.ToList();

            // Act
            sut.PuntearApuntesCommand.Execute(null);

            // Arrange
            A.CallTo(() => _bancosService.CrearPunteo(1, 2, -170, "*", null)).MustHaveHappenedOnceExactly();
            A.CallTo(() => _bancosService.CrearPunteo(1, 3, 70, "*", null)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void BancosViewModel_PuntearApuntes_SiElPrimerMovimientoEsNegativoLoSumaAlImporteRestante()
        {
            //Assert
            var _bancosService = A.Fake<IBancosService>();
            var _contabilidadService = A.Fake<IContabilidadService>();
            var _configuracion = A.Fake<IConfiguracion>();
            var _dialogService = A.Fake<IServicioDialogos>();
            var _pedidoCompraService = A.Fake<IPedidoCompraService>();
            A.CallTo(() => _bancosService.CrearPunteo(1, 2, -1, "*", null)).Returns(4);
            A.CallTo(() => _bancosService.CrearPunteo(1, 3, 11, "*", null)).Returns(5);
            var _abridorPedidos = A.Fake<IAbridorPedidos>();
            var _recursosHumanosService = A.Fake<IRecursosHumanosService>();
            var sut = new BancosViewModel(_bancosService, _contabilidadService, _configuracion, _dialogService, _pedidoCompraService, _abridorPedidos, _recursosHumanosService, A.Fake<IServicioExtractoProveedor>(), A.Fake<ISelectorProveedorService>());

            var apunteBanco = new ApunteBancarioDTO()
            {
                Id = 1,
                ImporteMovimiento = 10
            };
            var apunteContabilidad = new ContabilidadDTO()
            {
                Id = 2,
                Debe = -1
            };

            var apunteContabilidad2 = new ContabilidadDTO()
            {
                Id = 3,
                Debe = 11
            };
                        
            sut.ApuntesBanco = new ObservableCollection<ApunteBancarioWrapper>
            {
                new ApunteBancarioWrapper(apunteBanco)
            };
            sut.ApuntesContabilidad = new ObservableCollection<ContabilidadWrapper>
            {
                new ContabilidadWrapper(apunteContabilidad),
                new ContabilidadWrapper(apunteContabilidad2)
            };
            sut.ApuntesBancoSeleccionados = sut.ApuntesBanco.ToList();
            sut.ApuntesContabilidadSeleccionados = sut.ApuntesContabilidad.ToList();

            // Act
            sut.PuntearApuntesCommand.Execute(null);

            // Arrange
            A.CallTo(() => _bancosService.CrearPunteo(1, 2, -1, "*", null)).MustHaveHappenedOnceExactly();
            A.CallTo(() => _bancosService.CrearPunteo(1, 3, 11, "*", null)).MustHaveHappenedOnceExactly();            
        }

        [TestMethod]
        public void BancosViewModel_PuntearApuntes_SiHayDosApuntesDeCadaHaceTresLlamadasAlServicio()
        {
            //Assert
            var _bancosService = A.Fake<IBancosService>();
            var _contabilidadService = A.Fake<IContabilidadService>();
            var _configuracion = A.Fake<IConfiguracion>();
            var _dialogService = A.Fake<IServicioDialogos>();
            var _pedidoCompraService = A.Fake<IPedidoCompraService>();
            A.CallTo(() => _bancosService.CrearPunteo(1, 3, 60, "*", null)).Returns(4);
            A.CallTo(() => _bancosService.CrearPunteo(1, 4, 10, "*", null)).Returns(5);
            A.CallTo(() => _bancosService.CrearPunteo(2, 4, 30, "*", null)).Returns(6);
            var _abridorPedidos = A.Fake<IAbridorPedidos>();
            var _recursosHumanosService = A.Fake<IRecursosHumanosService>();
            var sut = new BancosViewModel(_bancosService, _contabilidadService, _configuracion, _dialogService, _pedidoCompraService, _abridorPedidos, _recursosHumanosService, A.Fake<IServicioExtractoProveedor>(), A.Fake<ISelectorProveedorService>());

            var apunteBanco = new ApunteBancarioDTO()
            {
                Id = 1,
                ImporteMovimiento = 70
            };
            var apunteBanco2 = new ApunteBancarioDTO()
            {
                Id = 2,
                ImporteMovimiento = 30
            };
            var apunteContabilidad = new ContabilidadDTO()
            {
                Id = 3,
                Debe = 60
            };

            var apunteContabilidad2 = new ContabilidadDTO()
            {
                Id = 4,
                Debe = 40
            };

            sut.ApuntesBanco = new ObservableCollection<ApunteBancarioWrapper>
            {
                new ApunteBancarioWrapper(apunteBanco),
                new ApunteBancarioWrapper(apunteBanco2)
            };
            sut.ApuntesContabilidad = new ObservableCollection<ContabilidadWrapper>
            {
                new ContabilidadWrapper(apunteContabilidad),
                new ContabilidadWrapper(apunteContabilidad2)
            };
            sut.ApuntesBancoSeleccionados = sut.ApuntesBanco.ToList();
            sut.ApuntesContabilidadSeleccionados = sut.ApuntesContabilidad.ToList();

            // Act
            sut.PuntearApuntesCommand.Execute(null);

            // Arrange
            A.CallTo(() => _bancosService.CrearPunteo(1, 3, 60, "*", null)).MustHaveHappenedOnceExactly();
            A.CallTo(() => _bancosService.CrearPunteo(1, 4, 10, "*", null)).MustHaveHappenedOnceExactly();
            A.CallTo(() => _bancosService.CrearPunteo(2, 4, 30, "*", null)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void BancosViewModel_PuntearApuntes_SiNoHayNingunoSeleccionadoNoSePuedePuntear()
        {
            //Assert
            var _bancosService = A.Fake<IBancosService>();
            var _contabilidadService = A.Fake<IContabilidadService>();
            var _configuracion = A.Fake<IConfiguracion>();
            var _dialogService = A.Fake<IServicioDialogos>();
            var _pedidoCompraService = A.Fake<IPedidoCompraService>();
            A.CallTo(() => _bancosService.CrearPunteo(1, 2, A<decimal>._, "*", null)).Returns(3);
            var _abridorPedidos = A.Fake<IAbridorPedidos>();
            var _recursosHumanosService = A.Fake<IRecursosHumanosService>();
            var sut = new BancosViewModel(_bancosService, _contabilidadService, _configuracion, _dialogService, _pedidoCompraService, _abridorPedidos, _recursosHumanosService, A.Fake<IServicioExtractoProveedor>(), A.Fake<ISelectorProveedorService>());

            sut.ApuntesBanco = new ObservableCollection<ApunteBancarioWrapper>();
            sut.ApuntesContabilidad = new ObservableCollection<ContabilidadWrapper>();
            sut.ApuntesBancoSeleccionados = sut.ApuntesBanco.ToList();
            sut.ApuntesContabilidadSeleccionados = sut.ApuntesContabilidad.ToList();

            // Act
            ((IRelayCommand)sut.PuntearApuntesCommand).NotifyCanExecuteChanged();

            // Arrange
            Assert.IsFalse(sut.PuntearApuntesCommand.CanExecute(null));
        }

        [TestMethod]
        public void BancosViewModel_PuntearApuntes_SiHaySeleccionadosApuntesQueSumanCeroSiSePuedePuntear()
        {
            //Assert
            var _bancosService = A.Fake<IBancosService>();
            var _contabilidadService = A.Fake<IContabilidadService>();
            var _configuracion = A.Fake<IConfiguracion>();
            var _dialogService = A.Fake<IServicioDialogos>();
            var _pedidoCompraService = A.Fake<IPedidoCompraService>();
            A.CallTo(() => _bancosService.CrearPunteo(1, 2, A<decimal>._, "*", null)).Returns(3);
            var _abridorPedidos = A.Fake<IAbridorPedidos>();
            var _recursosHumanosService = A.Fake<IRecursosHumanosService>();
            var sut = new BancosViewModel(_bancosService, _contabilidadService, _configuracion, _dialogService, _pedidoCompraService, _abridorPedidos, _recursosHumanosService, A.Fake<IServicioExtractoProveedor>(), A.Fake<ISelectorProveedorService>());

            sut.ApuntesBanco = new ObservableCollection<ApunteBancarioWrapper>();
            sut.ApuntesContabilidad = new ObservableCollection<ContabilidadWrapper>()
            {
                new ContabilidadWrapper(new ContabilidadDTO
                {
                    Debe = 10
                }),
                new ContabilidadWrapper(new ContabilidadDTO
                {
                    Haber = 10
                })
            };
            sut.ApuntesBancoSeleccionados = sut.ApuntesBanco.ToList();
            sut.ApuntesContabilidadSeleccionados = sut.ApuntesContabilidad.ToList();

            // Act
            ((IRelayCommand)sut.PuntearApuntesCommand).NotifyCanExecuteChanged();

            // Arrange
            Assert.IsTrue(sut.PuntearApuntesCommand.CanExecute(null));
        }

        [TestMethod]
        public void BancosViewModel_PuntearApuntes_LosApuntesCompletamentePunteadosNoSePunteanDeNuevo()
        {
            //Assert
            var _bancosService = A.Fake<IBancosService>();
            var _contabilidadService = A.Fake<IContabilidadService>();
            var _configuracion = A.Fake<IConfiguracion>();
            var _dialogService = A.Fake<IServicioDialogos>();
            var _pedidoCompraService = A.Fake<IPedidoCompraService>();
            A.CallTo(() => _bancosService.CrearPunteo(1, 3, A<decimal>._, "*", null)).Returns(4);
            A.CallTo(() => _bancosService.CrearPunteo(1, 4, A<decimal>._, "*", null)).Returns(5);
            A.CallTo(() => _bancosService.CrearPunteo(2, 3, A<decimal>._, "*", null)).Returns(6);
            A.CallTo(() => _bancosService.CrearPunteo(2, 4, A<decimal>._, "*", null)).Returns(7);
            var _abridorPedidos = A.Fake<IAbridorPedidos>();
            var _recursosHumanosService = A.Fake<IRecursosHumanosService>();
            var sut = new BancosViewModel(_bancosService, _contabilidadService, _configuracion, _dialogService, _pedidoCompraService, _abridorPedidos, _recursosHumanosService, A.Fake<IServicioExtractoProveedor>(), A.Fake<ISelectorProveedorService>());

            var apunteBanco = new ApunteBancarioDTO()
            {
                Id = 1,
                ImporteMovimiento = 70,
                EstadoPunteo = EstadoPunteo.CompletamentePunteado
            };
            var apunteBanco2 = new ApunteBancarioDTO()
            {
                Id = 2,
                ImporteMovimiento = 30
            };
            var apunteContabilidad = new ContabilidadDTO()
            {
                Id = 3,
                Debe = 70,
                EstadoPunteo = EstadoPunteo.CompletamentePunteado
            };

            var apunteContabilidad2 = new ContabilidadDTO()
            {
                Id = 4,
                Debe = 30
            };

            sut.ApuntesBanco = new ObservableCollection<ApunteBancarioWrapper>
            {
                new ApunteBancarioWrapper(apunteBanco),
                new ApunteBancarioWrapper(apunteBanco2)
            };
            sut.ApuntesContabilidad = new ObservableCollection<ContabilidadWrapper>
            {
                new ContabilidadWrapper(apunteContabilidad),
                new ContabilidadWrapper(apunteContabilidad2)
            };
            sut.ApuntesBancoSeleccionados = sut.ApuntesBanco.ToList();
            sut.ApuntesContabilidadSeleccionados = sut.ApuntesContabilidad.ToList();

            // Act
            sut.PuntearApuntesCommand.Execute(null);

            // Arrange
            A.CallTo(() => _bancosService.CrearPunteo(1, 3, A<decimal>._, "*", null)).MustNotHaveHappened();
            A.CallTo(() => _bancosService.CrearPunteo(1, 4, A<decimal>._, "*", null)).MustNotHaveHappened();
            A.CallTo(() => _bancosService.CrearPunteo(2, 3, A<decimal>._, "*", null)).MustNotHaveHappened();
            A.CallTo(() => _bancosService.CrearPunteo(2, 4, 30, "*", null)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void BancosViewModel_PuntearAutomaticamente_SiSoloHayDosApuntesDeMismaFechaYMismoImporteSePunteanEntreEllos()
        {
            //Assert
            var _bancosService = A.Fake<IBancosService>();
            var _contabilidadService = A.Fake<IContabilidadService>();
            var _configuracion = A.Fake<IConfiguracion>();
            var _dialogService = A.Fake<IServicioDialogos>();
            var _pedidoCompraService = A.Fake<IPedidoCompraService>();
            A.CallTo(() => _bancosService.CrearPunteo(1, 2, A<decimal>._, "*", null)).Returns(3);
            A.CallTo(() => _dialogService.ShowConfirmationAnswer(A<string>._, A<string>._)).Returns(true);
            var _abridorPedidos = A.Fake<IAbridorPedidos>();
            var _recursosHumanosService = A.Fake<IRecursosHumanosService>();
            var sut = new BancosViewModel(_bancosService, _contabilidadService, _configuracion, _dialogService, _pedidoCompraService, _abridorPedidos, _recursosHumanosService, A.Fake<IServicioExtractoProveedor>(), A.Fake<ISelectorProveedorService>());

            var apunteBanco = new ApunteBancarioDTO()
            {
                Id = 1,
                FechaOperacion = new DateTime(2024, 2, 5),
                ImporteMovimiento = 100
            };
            var apunteContabilidad = new ContabilidadDTO()
            {
                Id = 2,
                Fecha = new DateTime(2024, 2, 5),
                Debe = 100
            };

            sut.ApuntesBanco = new ObservableCollection<ApunteBancarioWrapper>
            {
                new ApunteBancarioWrapper(apunteBanco)
            };
            sut.ApuntesContabilidad = new ObservableCollection<ContabilidadWrapper>
            {
                new ContabilidadWrapper(apunteContabilidad)
            };


            // Act
            sut.PuntearAutomaticamenteCommand.Execute(null);

            // Arrange
            A.CallTo(() => _bancosService.CrearPunteo(1, 2, 100, "*", null)).MustHaveHappenedOnceExactly();
            Assert.AreEqual(EstadoPunteo.CompletamentePunteado, sut.ApuntesBanco.Single().EstadoPunteo);
            Assert.AreEqual(EstadoPunteo.CompletamentePunteado, sut.ApuntesContabilidad.Single().EstadoPunteo);
        }

        [TestMethod]
        public void BancosViewModel_PuntearAutomaticamente_SiHayVariosApuntesDeMismoImportePeroDistintaFechaNoSePunteanEntreEllos()
        {
            //Assert
            var _bancosService = A.Fake<IBancosService>();
            var _contabilidadService = A.Fake<IContabilidadService>();
            var _configuracion = A.Fake<IConfiguracion>();
            var _dialogService = A.Fake<IServicioDialogos>();
            var _pedidoCompraService = A.Fake<IPedidoCompraService>();
            A.CallTo(() => _bancosService.CrearPunteo(1, 2, A<decimal>._, "*", null)).Returns(3);
            A.CallTo(() => _dialogService.ShowConfirmationAnswer(A<string>._, A<string>._)).Returns(true);
            var _abridorPedidos = A.Fake<IAbridorPedidos>();
            var _recursosHumanosService = A.Fake<IRecursosHumanosService>();
            var sut = new BancosViewModel(_bancosService, _contabilidadService, _configuracion, _dialogService, _pedidoCompraService, _abridorPedidos, _recursosHumanosService, A.Fake<IServicioExtractoProveedor>(), A.Fake<ISelectorProveedorService>());

            var apunteBanco = new ApunteBancarioDTO()
            {
                Id = 1,
                FechaOperacion = new DateTime(2024, 2, 5),
                ImporteMovimiento = 100
            };
            var apunteContabilidad = new ContabilidadDTO()
            {
                Id = 2,
                Fecha = new DateTime(2024, 2, 6),
                Debe = 100
            };

            sut.ApuntesBanco = new ObservableCollection<ApunteBancarioWrapper>
            {
                new ApunteBancarioWrapper(apunteBanco)
            };
            sut.ApuntesContabilidad = new ObservableCollection<ContabilidadWrapper>
            {
                new ContabilidadWrapper(apunteContabilidad)
            };


            // Act
            sut.PuntearAutomaticamenteCommand.Execute(null);

            // Arrange
            A.CallTo(() => _bancosService.CrearPunteo(1, 2, A<decimal>._, "*", null)).MustNotHaveHappened();
        }

        [TestMethod]
        public void BancosViewModel_PuntearAutomaticamente_SiHayMasDeUnApunteDeMismoImporteYFechaNoSePunteanNinguno()
        {
            //Assert
            var _bancosService = A.Fake<IBancosService>();
            var _contabilidadService = A.Fake<IContabilidadService>();
            var _configuracion = A.Fake<IConfiguracion>();
            var _dialogService = A.Fake<IServicioDialogos>();
            var _pedidoCompraService = A.Fake<IPedidoCompraService>();
            A.CallTo(() => _bancosService.CrearPunteo(1, 2, A<decimal>._, "*", null)).Returns(3);
            A.CallTo(() => _bancosService.CrearPunteo(1, 3, A<decimal>._, "*", null)).Returns(4);
            A.CallTo(() => _dialogService.ShowConfirmationAnswer(A<string>._, A<string>._)).Returns(true);
            var _abridorPedidos = A.Fake<IAbridorPedidos>();
            var _recursosHumanosService = A.Fake<IRecursosHumanosService>();
            var sut = new BancosViewModel(_bancosService, _contabilidadService, _configuracion, _dialogService, _pedidoCompraService, _abridorPedidos, _recursosHumanosService, A.Fake<IServicioExtractoProveedor>(), A.Fake<ISelectorProveedorService>());

            var apunteBanco = new ApunteBancarioDTO()
            {
                Id = 1,
                FechaOperacion = new DateTime(2024, 2, 5),
                ImporteMovimiento = 100
            };
            var apunteContabilidad = new ContabilidadDTO()
            {
                Id = 2,
                Fecha = new DateTime(2024, 2, 5),
                Debe = 100
            };
            var apunteContabilidad2 = new ContabilidadDTO()
            {
                Id = 3,
                Fecha = new DateTime(2024, 2, 5),
                Debe = 100
            };

            sut.ApuntesBanco = new ObservableCollection<ApunteBancarioWrapper>
            {
                new ApunteBancarioWrapper(apunteBanco)
            };
            sut.ApuntesContabilidad = new ObservableCollection<ContabilidadWrapper>
            {
                new ContabilidadWrapper(apunteContabilidad),
                new ContabilidadWrapper(apunteContabilidad2)
            };


            // Act
            sut.PuntearAutomaticamenteCommand.Execute(null);

            // Arrange
            A.CallTo(() => _bancosService.CrearPunteo(1, 2, A<decimal>._, "*", null)).MustNotHaveHappened();
            A.CallTo(() => _bancosService.CrearPunteo(1, 3, A<decimal>._, "*", null)).MustNotHaveHappened();
        }

        [TestMethod]
        public void BancosViewModel_PuntearAutomaticamente_SiHayVariosApuntesDeMismaFechaYMismoImporteSePunteanTodosEllos()
        {
            //Assert
            var _bancosService = A.Fake<IBancosService>();
            var _contabilidadService = A.Fake<IContabilidadService>();
            var _configuracion = A.Fake<IConfiguracion>();
            var _dialogService = A.Fake<IServicioDialogos>();
            var _pedidoCompraService = A.Fake<IPedidoCompraService>();
            A.CallTo(() => _bancosService.CrearPunteo(1, 2, A<decimal>._, "*", null)).Returns(3);
            A.CallTo(() => _bancosService.CrearPunteo(3, 4, A<decimal>._, "*", null)).Returns(4);
            A.CallTo(() => _dialogService.ShowConfirmationAnswer(A<string>._, A<string>._)).Returns(true);
            var _abridorPedidos = A.Fake<IAbridorPedidos>();
            var _recursosHumanosService = A.Fake<IRecursosHumanosService>();
            var sut = new BancosViewModel(_bancosService, _contabilidadService, _configuracion, _dialogService, _pedidoCompraService, _abridorPedidos, _recursosHumanosService, A.Fake<IServicioExtractoProveedor>(), A.Fake<ISelectorProveedorService>());

            var apunteBanco = new ApunteBancarioDTO()
            {
                Id = 1,
                FechaOperacion = new DateTime(2024, 2, 5),
                ImporteMovimiento = 100
            };
            var apunteContabilidad = new ContabilidadDTO()
            {
                Id = 2,
                Fecha = new DateTime(2024, 2, 5),
                Debe = 100
            };
            var apunteBanco2 = new ApunteBancarioDTO()
            {
                Id = 3,
                FechaOperacion = new DateTime(2024, 2, 6),
                ImporteMovimiento = -70
            };
            var apunteContabilidad2 = new ContabilidadDTO()
            {
                Id = 4,
                Fecha = new DateTime(2024, 2, 6),
                Haber = 70
            };

            sut.ApuntesBanco = new ObservableCollection<ApunteBancarioWrapper>
            {
                new ApunteBancarioWrapper(apunteBanco),
                new ApunteBancarioWrapper(apunteBanco2)
            };
            sut.ApuntesContabilidad = new ObservableCollection<ContabilidadWrapper>
            {
                new ContabilidadWrapper(apunteContabilidad),
                new ContabilidadWrapper(apunteContabilidad2)
            };


            // Act
            sut.PuntearAutomaticamenteCommand.Execute(null);

            // Arrange
            A.CallTo(() => _bancosService.CrearPunteo(1, 2, 100, "*", null)).MustHaveHappenedOnceExactly();
            A.CallTo(() => _bancosService.CrearPunteo(3, 4, -70, "*", null)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void BancosViewModel_PuntearAutomaticamente_LosApuntesCompletamentePunteadosSeIgnoran()
        {
            //Assert
            var _bancosService = A.Fake<IBancosService>();
            var _contabilidadService = A.Fake<IContabilidadService>();
            var _configuracion = A.Fake<IConfiguracion>();
            var _dialogService = A.Fake<IServicioDialogos>();
            var _pedidoCompraService = A.Fake<IPedidoCompraService>();
            A.CallTo(() => _bancosService.CrearPunteo(1, 2, A<decimal>._, "*", null)).Returns(3);
            A.CallTo(() => _bancosService.CrearPunteo(1, 3, A<decimal>._, "*", null)).Returns(4);
            A.CallTo(() => _dialogService.ShowConfirmationAnswer(A<string>._, A<string>._)).Returns(true);
            var _abridorPedidos = A.Fake<IAbridorPedidos>();
            var _recursosHumanosService = A.Fake<IRecursosHumanosService>();
            var sut = new BancosViewModel(_bancosService, _contabilidadService, _configuracion, _dialogService, _pedidoCompraService, _abridorPedidos, _recursosHumanosService, A.Fake<IServicioExtractoProveedor>(), A.Fake<ISelectorProveedorService>());

            var apunteBanco = new ApunteBancarioDTO()
            {
                Id = 1,
                FechaOperacion = new DateTime(2024, 2, 5),
                ImporteMovimiento = 100,
                EstadoPunteo = EstadoPunteo.CompletamentePunteado
            };
            var apunteContabilidad = new ContabilidadDTO()
            {
                Id = 2,
                Fecha = new DateTime(2024, 2, 5),
                Debe = 100
            };
            
            sut.ApuntesBanco = new ObservableCollection<ApunteBancarioWrapper>
            {
                new ApunteBancarioWrapper(apunteBanco)
            };
            sut.ApuntesContabilidad = new ObservableCollection<ContabilidadWrapper>
            {
                new ContabilidadWrapper(apunteContabilidad)
            };


            // Act
            sut.PuntearAutomaticamenteCommand.Execute(null);

            // Arrange
            A.CallTo(() => _bancosService.CrearPunteo(1, 2, A<decimal>._, "*", null)).MustNotHaveHappened();
        }

        #region Tests para EsUsuarioAdministracion (Issue #285)

        [TestMethod]
        public void BancosViewModel_EsUsuarioAdministracion_SiUsuarioEstaEnGrupoAdministracion_DevuelveTrue()
        {
            // Arrange
            var _bancosService = A.Fake<IBancosService>();
            var _contabilidadService = A.Fake<IContabilidadService>();
            var _configuracion = A.Fake<IConfiguracion>();
            var _dialogService = A.Fake<IServicioDialogos>();
            var _pedidoCompraService = A.Fake<IPedidoCompraService>();
            var _abridorPedidos = A.Fake<IAbridorPedidos>();
            var _recursosHumanosService = A.Fake<IRecursosHumanosService>();
            A.CallTo(() => _configuracion.UsuarioEnGrupo(Nesto.Infrastructure.Shared.Constantes.GruposSeguridad.ADMINISTRACION))
                .Returns(true);

            var sut = new BancosViewModel(_bancosService, _contabilidadService, _configuracion, _dialogService, _pedidoCompraService, _abridorPedidos, _recursosHumanosService, A.Fake<IServicioExtractoProveedor>(), A.Fake<ISelectorProveedorService>());

            // Act
            bool resultado = sut.EsUsuarioAdministracion;

            // Assert
            Assert.IsTrue(resultado);
        }

        [TestMethod]
        public void BancosViewModel_EsUsuarioAdministracion_SiUsuarioNoEstaEnGrupoAdministracion_DevuelveFalse()
        {
            // Arrange
            var _bancosService = A.Fake<IBancosService>();
            var _contabilidadService = A.Fake<IContabilidadService>();
            var _configuracion = A.Fake<IConfiguracion>();
            var _dialogService = A.Fake<IServicioDialogos>();
            var _pedidoCompraService = A.Fake<IPedidoCompraService>();
            var _abridorPedidos = A.Fake<IAbridorPedidos>();
            var _recursosHumanosService = A.Fake<IRecursosHumanosService>();
            A.CallTo(() => _configuracion.UsuarioEnGrupo(Nesto.Infrastructure.Shared.Constantes.GruposSeguridad.ADMINISTRACION))
                .Returns(false);

            var sut = new BancosViewModel(_bancosService, _contabilidadService, _configuracion, _dialogService, _pedidoCompraService, _abridorPedidos, _recursosHumanosService, A.Fake<IServicioExtractoProveedor>(), A.Fake<ISelectorProveedorService>());

            // Act
            bool resultado = sut.EsUsuarioAdministracion;

            // Assert
            Assert.IsFalse(resultado);
        }

        #endregion

        #region Tests para DeshacerConciliacionAnteriorCommand (Issue #285)

        [TestMethod]
        public void BancosViewModel_DeshacerConciliacionAnteriorCommand_SiUsuarioNoEsAdministrador_NoSePuedeEjecutar()
        {
            // Arrange
            var _bancosService = A.Fake<IBancosService>();
            var _contabilidadService = A.Fake<IContabilidadService>();
            var _configuracion = A.Fake<IConfiguracion>();
            var _dialogService = A.Fake<IServicioDialogos>();
            var _pedidoCompraService = A.Fake<IPedidoCompraService>();
            var _abridorPedidos = A.Fake<IAbridorPedidos>();
            var _recursosHumanosService = A.Fake<IRecursosHumanosService>();
            A.CallTo(() => _configuracion.UsuarioEnGrupo(Nesto.Infrastructure.Shared.Constantes.GruposSeguridad.ADMINISTRACION))
                .Returns(false);

            var sut = new BancosViewModel(_bancosService, _contabilidadService, _configuracion, _dialogService, _pedidoCompraService, _abridorPedidos, _recursosHumanosService, A.Fake<IServicioExtractoProveedor>(), A.Fake<ISelectorProveedorService>());

            // Act
            bool canExecute = sut.DeshacerConciliacionAnteriorCommand.CanExecute(null);

            // Assert
            Assert.IsFalse(canExecute);
        }

        [TestMethod]
        public void BancosViewModel_DeshacerConciliacionAnteriorCommand_SiUsuarioEsAdministrador_SePuedeEjecutar()
        {
            // Arrange
            var _bancosService = A.Fake<IBancosService>();
            var _contabilidadService = A.Fake<IContabilidadService>();
            var _configuracion = A.Fake<IConfiguracion>();
            var _dialogService = A.Fake<IServicioDialogos>();
            var _pedidoCompraService = A.Fake<IPedidoCompraService>();
            var _abridorPedidos = A.Fake<IAbridorPedidos>();
            var _recursosHumanosService = A.Fake<IRecursosHumanosService>();
            A.CallTo(() => _configuracion.UsuarioEnGrupo(Nesto.Infrastructure.Shared.Constantes.GruposSeguridad.ADMINISTRACION))
                .Returns(true);

            var sut = new BancosViewModel(_bancosService, _contabilidadService, _configuracion, _dialogService, _pedidoCompraService, _abridorPedidos, _recursosHumanosService, A.Fake<IServicioExtractoProveedor>(), A.Fake<ISelectorProveedorService>());

            // Act
            bool canExecute = sut.DeshacerConciliacionAnteriorCommand.CanExecute(null);

            // Assert
            Assert.IsTrue(canExecute);
        }

        [TestMethod]
        public async Task BancosViewModel_DeshacerConciliacionAnteriorCommand_SiSeConfirmaYExistenConciliaciones_LlamaAlServicioConApunteContabilidadId()
        {
            // Arrange
            int apunteContabilidadId = 12345;
            var _bancosService = A.Fake<IBancosService>();
            var _contabilidadService = A.Fake<IContabilidadService>();
            var _configuracion = A.Fake<IConfiguracion>();
            var _dialogService = A.Fake<IServicioDialogos>();
            var _pedidoCompraService = A.Fake<IPedidoCompraService>();
            var _abridorPedidos = A.Fake<IAbridorPedidos>();
            var _recursosHumanosService = A.Fake<IRecursosHumanosService>();

            A.CallTo(() => _configuracion.UsuarioEnGrupo(Nesto.Infrastructure.Shared.Constantes.GruposSeguridad.ADMINISTRACION))
                .Returns(true);

            // Simular GetText para devolver el número de orden
            A.CallTo(() => _dialogService.GetText(A<string>._, A<string>._)).Returns(apunteContabilidadId.ToString());

            // Simular confirmación
            A.CallTo(() => _dialogService.ShowConfirmationAnswer(A<string>._, A<string>._)).Returns(true);

            A.CallTo(() => _bancosService.DeshacerConciliacionPorApunte(apunteContabilidadId))
                .Returns(Task.FromResult(new List<ConciliacionEliminadaDTO>
                {
                    new ConciliacionEliminadaDTO { Id = 1, ApunteContabilidadId = apunteContabilidadId, ImportePunteado = 100m }
                }));

            var sut = new BancosViewModel(_bancosService, _contabilidadService, _configuracion, _dialogService, _pedidoCompraService, _abridorPedidos, _recursosHumanosService, A.Fake<IServicioExtractoProveedor>(), A.Fake<ISelectorProveedorService>());

            // Act
            sut.DeshacerConciliacionAnteriorCommand.Execute(null);

            // Assert (esperar para que se ejecute el async)
            await Task.Delay(100);
            A.CallTo(() => _bancosService.DeshacerConciliacionPorApunte(apunteContabilidadId))
                .MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task BancosViewModel_DeshacerConciliacionAnteriorCommand_SiNoSeConfirma_NoLlamaAlServicio()
        {
            // Arrange
            var _bancosService = A.Fake<IBancosService>();
            var _contabilidadService = A.Fake<IContabilidadService>();
            var _configuracion = A.Fake<IConfiguracion>();
            var _dialogService = A.Fake<IServicioDialogos>();
            var _pedidoCompraService = A.Fake<IPedidoCompraService>();
            var _abridorPedidos = A.Fake<IAbridorPedidos>();
            var _recursosHumanosService = A.Fake<IRecursosHumanosService>();

            A.CallTo(() => _configuracion.UsuarioEnGrupo(Nesto.Infrastructure.Shared.Constantes.GruposSeguridad.ADMINISTRACION))
                .Returns(true);

            // Simular GetText
            A.CallTo(() => _dialogService.GetText(A<string>._, A<string>._)).Returns("12345");

            // Simular cancelación de confirmación
            A.CallTo(() => _dialogService.ShowConfirmationAnswer(A<string>._, A<string>._)).Returns(false);

            var sut = new BancosViewModel(_bancosService, _contabilidadService, _configuracion, _dialogService, _pedidoCompraService, _abridorPedidos, _recursosHumanosService, A.Fake<IServicioExtractoProveedor>(), A.Fake<ISelectorProveedorService>());

            // Act
            sut.DeshacerConciliacionAnteriorCommand.Execute(null);

            // Assert
            await Task.Delay(100);
            A.CallTo(() => _bancosService.DeshacerConciliacionPorApunte(A<int>._))
                .MustNotHaveHappened();
        }

        [TestMethod]
        public async Task BancosViewModel_DeshacerConciliacionAnteriorCommand_SiNoExistenConciliaciones_MuestraNotificacion()
        {
            // Arrange
            int apunteContabilidadId = 12345;
            var _bancosService = A.Fake<IBancosService>();
            var _contabilidadService = A.Fake<IContabilidadService>();
            var _configuracion = A.Fake<IConfiguracion>();
            var _dialogService = A.Fake<IServicioDialogos>();
            var _pedidoCompraService = A.Fake<IPedidoCompraService>();
            var _abridorPedidos = A.Fake<IAbridorPedidos>();
            var _recursosHumanosService = A.Fake<IRecursosHumanosService>();

            A.CallTo(() => _configuracion.UsuarioEnGrupo(Nesto.Infrastructure.Shared.Constantes.GruposSeguridad.ADMINISTRACION))
                .Returns(true);

            // Simular GetText
            A.CallTo(() => _dialogService.GetText(A<string>._, A<string>._)).Returns(apunteContabilidadId.ToString());

            // Simular confirmación
            A.CallTo(() => _dialogService.ShowConfirmationAnswer(A<string>._, A<string>._)).Returns(true);

            A.CallTo(() => _bancosService.DeshacerConciliacionPorApunte(apunteContabilidadId))
                .Returns(Task.FromResult(new List<ConciliacionEliminadaDTO>()));

            var sut = new BancosViewModel(_bancosService, _contabilidadService, _configuracion, _dialogService, _pedidoCompraService, _abridorPedidos, _recursosHumanosService, A.Fake<IServicioExtractoProveedor>(), A.Fake<ISelectorProveedorService>());
            bool notificacionMostrada = false;
            A.CallTo(() => _dialogService.ShowNotification(A<string>._))
                .Invokes(() => notificacionMostrada = true);

            // Act
            sut.DeshacerConciliacionAnteriorCommand.Execute(null);

            // Assert
            await Task.Delay(100);
            Assert.IsTrue(notificacionMostrada);
        }

        [TestMethod]
        public void BancosViewModel_DeshacerConciliacionAnteriorCommand_SiElInputNoEsNumero_NoLlamaAlServicio()
        {
            // Arrange
            var _bancosService = A.Fake<IBancosService>();
            var _contabilidadService = A.Fake<IContabilidadService>();
            var _configuracion = A.Fake<IConfiguracion>();
            var _dialogService = A.Fake<IServicioDialogos>();
            var _pedidoCompraService = A.Fake<IPedidoCompraService>();
            var _abridorPedidos = A.Fake<IAbridorPedidos>();
            var _recursosHumanosService = A.Fake<IRecursosHumanosService>();

            A.CallTo(() => _configuracion.UsuarioEnGrupo(Nesto.Infrastructure.Shared.Constantes.GruposSeguridad.ADMINISTRACION))
                .Returns(true);

            // Simular GetText con texto no numérico
            A.CallTo(() => _dialogService.GetText(A<string>._, A<string>._)).Returns("texto_no_valido");

            var sut = new BancosViewModel(_bancosService, _contabilidadService, _configuracion, _dialogService, _pedidoCompraService, _abridorPedidos, _recursosHumanosService, A.Fake<IServicioExtractoProveedor>(), A.Fake<ISelectorProveedorService>());

            // Act
            sut.DeshacerConciliacionAnteriorCommand.Execute(null);

            // Assert
            A.CallTo(() => _bancosService.DeshacerConciliacionPorApunte(A<int>._))
                .MustNotHaveHappened();
        }

        [TestMethod]
        public void BancosViewModel_DeshacerConciliacionAnteriorCommand_SiElUsuarioCancelaElInput_NoLlamaAlServicio()
        {
            // Arrange
            var _bancosService = A.Fake<IBancosService>();
            var _contabilidadService = A.Fake<IContabilidadService>();
            var _configuracion = A.Fake<IConfiguracion>();
            var _dialogService = A.Fake<IServicioDialogos>();
            var _pedidoCompraService = A.Fake<IPedidoCompraService>();
            var _abridorPedidos = A.Fake<IAbridorPedidos>();
            var _recursosHumanosService = A.Fake<IRecursosHumanosService>();

            A.CallTo(() => _configuracion.UsuarioEnGrupo(Nesto.Infrastructure.Shared.Constantes.GruposSeguridad.ADMINISTRACION))
                .Returns(true);

            // Simular cancelación del input
            A.CallTo(() => _dialogService.GetText(A<string>._, A<string>._)).Returns(null);

            var sut = new BancosViewModel(_bancosService, _contabilidadService, _configuracion, _dialogService, _pedidoCompraService, _abridorPedidos, _recursosHumanosService, A.Fake<IServicioExtractoProveedor>(), A.Fake<ISelectorProveedorService>());

            // Act
            sut.DeshacerConciliacionAnteriorCommand.Execute(null);

            // Assert
            A.CallTo(() => _bancosService.DeshacerConciliacionPorApunte(A<int>._))
                .MustNotHaveHappened();
        }

        #endregion

        #region BancoSeleccionado

        [TestMethod]
        public void BancosViewModel_AlCambiarBancoSeleccionado_GuardaElParametroDelBanco()
        {
            // Arrange
            var _bancosService = A.Fake<IBancosService>();
            var _contabilidadService = A.Fake<IContabilidadService>();
            var _configuracion = A.Fake<IConfiguracion>();
            var _dialogService = A.Fake<IServicioDialogos>();
            var _pedidoCompraService = A.Fake<IPedidoCompraService>();
            var _abridorPedidos = A.Fake<IAbridorPedidos>();
            var _recursosHumanosService = A.Fake<IRecursosHumanosService>();
            var sut = new BancosViewModel(_bancosService, _contabilidadService, _configuracion, _dialogService, _pedidoCompraService, _abridorPedidos, _recursosHumanosService, A.Fake<IServicioExtractoProveedor>(), A.Fake<ISelectorProveedorService>());

            var bancoFake = A.Fake<IBancoConciliacion>();
            A.CallTo(() => bancoFake.Banco).Returns(new BancoDTO { Codigo = "TEST01" });
            sut.ListaBancos = new List<IBancoConciliacion> { bancoFake };

            // Act
            sut.BancoSeleccionado = bancoFake;

            // Assert
            A.CallTo(() => _configuracion.GuardarParametro(
                A<string>.Ignored,
                Nesto.Infrastructure.Shared.Parametros.Claves.ConciliacionBancariaUltimoBanco,
                "TEST01"))
                .MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void BancosViewModel_AlCambiarABancoConLasMismasFechas_CargaLosApuntesDelBancoNuevo()
        {
            // Regresión (Carlos 23/12/26): al cambiar el banco en el combo no se recargaban los movimientos si el banco nuevo tenía
            // la misma fecha hasta que el anterior (la carga colgaba del setter de FechaHasta, que solo carga si la fecha cambia).
            var _bancosService = A.Fake<IBancosService>();
            var sut = new BancosViewModel(_bancosService, A.Fake<IContabilidadService>(), A.Fake<IConfiguracion>(), A.Fake<IServicioDialogos>(),
                A.Fake<IPedidoCompraService>(), A.Fake<IAbridorPedidos>(), A.Fake<IRecursosHumanosService>(), A.Fake<IServicioExtractoProveedor>(), A.Fake<ISelectorProveedorService>());
            var bancoA = A.Fake<IBancoConciliacion>();
            A.CallTo(() => bancoA.Banco).Returns(new BancoDTO { Codigo = "A" });
            var bancoB = A.Fake<IBancoConciliacion>();
            A.CallTo(() => bancoB.Banco).Returns(new BancoDTO { Codigo = "B" });
            sut.ListaBancos = new List<IBancoConciliacion> { bancoA, bancoB };
            sut.BancoSeleccionado = bancoA; // sin fechas guardadas: hoy para los dos

            sut.BancoSeleccionado = bancoB;

            A.CallTo(() => _bancosService.LeerApuntesBanco(A<string>.Ignored, "B", A<DateTime>.Ignored, A<DateTime>.Ignored))
                .MustHaveHappenedOnceExactly();
        }

        #endregion
    }

}

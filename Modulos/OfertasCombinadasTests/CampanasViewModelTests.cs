using ControlesUsuario.Dialogs;
using ControlesUsuario.Services;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.OfertasCombinadas.Interfaces;
using Nesto.Modulos.OfertasCombinadas.Models;
using Nesto.Modulos.OfertasCombinadas.ViewModels;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nesto.Modulos.OfertasCombinadasTests
{
    /// <summary>
    /// NestoAPI#423: pestaña de Campañas. Hasta ahora las campañas comerciales vivían solo en las
    /// reglas de catálogo de PrestaShop —el profesional no se llevaba el descuento, y en 502
    /// productos de las rebajas de verano de 2026 acababa pagando MÁS que el público— y meterlas
    /// en Nesto era teclear INSERTs a mano.
    ///
    /// Lo que más se prueba aquí es la conversión porcentaje ↔ tanto por uno. Es la parte que
    /// puede hacer daño de verdad: la rejilla habla en porcentajes (20 = 20 %) porque es como se
    /// habla de una campaña, pero la tabla y la API trabajan en tanto por uno (0,20). Colar un 20
    /// donde va un 0,20 sería un 2.000 % de descuento.
    /// </summary>
    [TestClass]
    public class CampanasViewModelTests
    {
        private IOfertasCombinadasService _service;
        private IConfiguracion _configuracion;
        private IServicioDialogos _dialogService;
        private IServicioProducto _servicioProducto;

        [TestInitialize]
        public void Setup()
        {
            _service = A.Fake<IOfertasCombinadasService>();
            _configuracion = A.Fake<IConfiguracion>();
            _dialogService = A.Fake<IServicioDialogos>();
            _servicioProducto = A.Fake<IServicioProducto>();

            A.CallTo(() => _service.GetOfertasCombinadas(A<string>._, A<bool>._))
                .Returns(Task.FromResult(new List<OfertaCombinadaModel>()));
            A.CallTo(() => _service.GetOfertasPermitidasFamilia(A<string>._))
                .Returns(Task.FromResult(new List<OfertaPermitidaFamiliaModel>()));
            A.CallTo(() => _service.GetOfertasEscalonadas(A<string>._, A<bool>._))
                .Returns(Task.FromResult(new List<OfertaEscalonadaModel>()));
            A.CallTo(() => _service.GetCampanas(A<bool>._, A<bool>._))
                .Returns(Task.FromResult(new List<CampanaModel>()));
        }

        private OfertasCombinadasViewModel CrearViewModel()
        {
            return new OfertasCombinadasViewModel(_service, _configuracion, _dialogService, _servicioProducto);
        }


        /// <summary>
        /// ShowConfirmationAnswer devuelve true solo si el usuario pulsa Aceptar.
        /// </summary>
        private void ResponderALaConfirmacion(ResultadoBoton respuesta)
        {
            A.CallTo(() => _dialogService.ShowConfirmationAnswer(A<string>._, A<string>._))
                .Returns(respuesta == ResultadoBoton.OK);
        }

        #region La conversión de porcentajes

        [TestMethod]
        public void Wrapper_DesdeElModelo_ConvierteTantoPorUnoAPorcentaje()
        {
            var wrapper = new CampanaWrapper(new CampanaModel { Descuento = 0.20M, DescuentoPublico = 0.15M });

            Assert.AreEqual(20M, wrapper.DescuentoPorcentaje);
            Assert.AreEqual(15M, wrapper.DescuentoPublicoPorcentaje);
        }

        [TestMethod]
        public void Wrapper_HaciaElModelo_ConviertePorcentajeATantoPorUno()
        {
            var wrapper = new CampanaWrapper { Producto = "44166", DescuentoPorcentaje = 20M, DescuentoPublicoPorcentaje = 15M };

            CampanaModel modelo = wrapper.AModelo();

            Assert.AreEqual(0.20M, modelo.Descuento);
            Assert.AreEqual(0.15M, modelo.DescuentoPublico);
        }

        // Nulo significa "el público se lleva el mismo porcentaje que el profesional", que NO es lo
        // mismo que un 0 % (eso sería "al público no le rebajamos nada").
        [TestMethod]
        public void Wrapper_SinDescuentoPublico_ViajaNuloYNoCero()
        {
            var wrapper = new CampanaWrapper { Producto = "44166", DescuentoPorcentaje = 20M, DescuentoPublicoPorcentaje = null };

            Assert.IsNull(wrapper.AModelo().DescuentoPublico);
        }

        [TestMethod]
        public void Wrapper_IdaYVuelta_NoPierdeElValor()
        {
            var original = new CampanaModel { Descuento = 0.075M, DescuentoPublico = 0.125M, Producto = "44166" };

            CampanaModel vuelta = new CampanaWrapper(original).AModelo();

            Assert.AreEqual(0.075M, vuelta.Descuento);
            Assert.AreEqual(0.125M, vuelta.DescuentoPublico);
        }

        #endregion

        #region Alta

        // Audiencia 2 y desde hoy: lo que se quiere el 99 % de las veces, y lo que menos sorprende
        // si alguien guarda sin mirar.
        [TestMethod]
        public void NuevaCampana_TraePorDefectoProfesionalesYPublicoDesdeHoy()
        {
            var vm = CrearViewModel();

            vm.NuevaCampanaCommand.Execute(null);

            CampanaWrapper nueva = vm.Campanas.Single();
            Assert.AreEqual(2, nueva.AudienciaOferta);
            Assert.AreEqual(DateTime.Today, nueva.FechaDesde);
            Assert.AreEqual(0, nueva.Id);
        }

        [TestMethod]
        public async Task GuardarCampana_ConProductoYFamiliaALaVez_NiSiquieraLlamaAlServicio()
        {
            var vm = CrearViewModel();
            var campana = new CampanaWrapper { Producto = "44166", Familia = "Ufaes", DescuentoPorcentaje = 20M };

            vm.GuardarCampanaCommand.Execute(campana);
            await Task.Delay(50);

            A.CallTo(() => _service.CreateCampana(A<CampanaModel>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task GuardarCampana_SinDescuento_NiSiquieraLlamaAlServicio()
        {
            var vm = CrearViewModel();
            var campana = new CampanaWrapper { Producto = "44166", DescuentoPorcentaje = 0M };

            vm.GuardarCampanaCommand.Execute(campana);
            await Task.Delay(50);

            A.CallTo(() => _service.CreateCampana(A<CampanaModel>._)).MustNotHaveHappened();
        }

        /// <summary>
        /// NestoAPI#437: una fila puede llevar precio fijo SIN descuento ("este producto a 10 €").
        /// Antes la validación local exigía descuento &gt; 0 y esa fila no se podía ni guardar.
        /// </summary>
        [TestMethod]
        public async Task GuardarCampana_SoloPrecioFijo_EsValidaYLlamaAlServicio()
        {
            A.CallTo(() => _service.CreateCampana(A<CampanaModel>._))
                .Returns(Task.FromResult(new CampanaModel { Id = 778, Producto = "44166", PrecioFijo = 10M }));
            var vm = CrearViewModel();
            var campana = new CampanaWrapper { Producto = "44166", DescuentoPorcentaje = 0M, PrecioFijo = 10M };

            vm.GuardarCampanaCommand.Execute(campana);
            await Task.Delay(50);

            A.CallTo(() => _service.CreateCampana(A<CampanaModel>.That.Matches(
                    m => m.PrecioFijo == 10M && m.Descuento == 0M)))
                .MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void CampanaWrapper_PrecioFijo_ViajaEnEurosSinLaConversionDeLosDescuentos()
        {
            var wrapper = new CampanaWrapper(new CampanaModel { Producto = "44166", PrecioFijo = 9.95M, Descuento = 0.10M });

            Assert.AreEqual(9.95M, wrapper.PrecioFijo, "En euros tal cual, no como los % (x100)");
            Assert.AreEqual(9.95M, wrapper.AModelo().PrecioFijo);
        }

        [TestMethod]
        public async Task GuardarCampana_Nueva_CreaYSeQuedaConLoQueDevuelveElServidor()
        {
            A.CallTo(() => _service.CreateCampana(A<CampanaModel>._))
                .Returns(Task.FromResult(new CampanaModel
                {
                    Id = 777, Producto = "44166", Descuento = 0.20M, AudienciaOferta = 2, Vigente = true
                }));
            var vm = CrearViewModel();
            var campana = new CampanaWrapper { Producto = "44166", DescuentoPorcentaje = 20M, AudienciaOferta = 2 };

            vm.GuardarCampanaCommand.Execute(campana);
            await Task.Delay(50);

            A.CallTo(() => _service.CreateCampana(A<CampanaModel>.That.Matches(c => c.Descuento == 0.20M)))
                .MustHaveHappenedOnceExactly();
            Assert.AreEqual(777, campana.Id);
            Assert.IsTrue(campana.Vigente);
            Assert.IsFalse(campana.HaCambiado, "Recien guardada no puede quedar marcada como sucia");
        }

        [TestMethod]
        public async Task GuardarCampana_Existente_ActualizaEnVezDeCrear()
        {
            A.CallTo(() => _service.UpdateCampana(A<int>._, A<CampanaModel>._))
                .Returns(Task.FromResult(new CampanaModel { Id = 500, Producto = "44166", Descuento = 0.10M }));
            var vm = CrearViewModel();
            var campana = new CampanaWrapper(new CampanaModel { Id = 500, Producto = "44166", Descuento = 0.20M })
            {
                DescuentoPorcentaje = 10M
            };

            vm.GuardarCampanaCommand.Execute(campana);
            await Task.Delay(50);

            A.CallTo(() => _service.UpdateCampana(500, A<CampanaModel>._)).MustHaveHappenedOnceExactly();
            A.CallTo(() => _service.CreateCampana(A<CampanaModel>._)).MustNotHaveHappened();
        }

        #endregion

        #region Carga y borrado

        [TestMethod]
        public async Task Cargar_TraeLasCampanasDelServicio()
        {
            A.CallTo(() => _service.GetCampanas(A<bool>._, A<bool>._))
                .Returns(Task.FromResult(new List<CampanaModel>
                {
                    new CampanaModel { Id = 1, Familia = "Ufaes", Descuento = 0.15M, Vigente = true },
                    new CampanaModel { Id = 2, Producto = "44166", Descuento = 0.20M, Vigente = false }
                }));
            var vm = CrearViewModel();

            vm.CargarCommand.Execute(null);
            await Task.Delay(80);

            Assert.AreEqual(2, vm.Campanas.Count);
            Assert.AreEqual(15M, vm.Campanas.First().DescuentoPorcentaje);
        }

        // Por defecto («Solo activas» marcada) solo las vivas: la lista es el histórico entero y
        // las del año pasado esconderían las que están corriendo.
        [TestMethod]
        public async Task PorDefecto_NoSePidenLasCaducadas()
        {
            var vm = CrearViewModel();
            await Task.Delay(80);

            Assert.IsTrue(vm.SoloActivas);
            A.CallTo(() => _service.GetCampanas(false, A<bool>._)).MustHaveHappened();
            A.CallTo(() => _service.GetCampanas(true, A<bool>._)).MustNotHaveHappened();
        }

        // Una fila que nunca se guardó no existe en el servidor: quitarla es cosa de la rejilla.
        [TestMethod]
        public async Task EliminarCampana_SinGuardar_LaQuitaSinLlamarAlServicio()
        {
            var vm = CrearViewModel();
            vm.NuevaCampanaCommand.Execute(null);
            CampanaWrapper nueva = vm.Campanas.Single();

            vm.EliminarCampanaCommand.Execute(nueva);
            await Task.Delay(50);

            Assert.AreEqual(0, vm.Campanas.Count);
            A.CallTo(() => _service.DeleteCampana(A<int>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task EliminarCampana_Guardada_PideConfirmacionYBorra()
        {
            ResponderALaConfirmacion(ResultadoBoton.OK);
            var vm = CrearViewModel();
            var campana = new CampanaWrapper(new CampanaModel { Id = 500, Producto = "44166" });
            vm.Campanas.Add(campana);

            vm.EliminarCampanaCommand.Execute(campana);
            await Task.Delay(50);

            A.CallTo(() => _service.DeleteCampana(500)).MustHaveHappenedOnceExactly();
            Assert.AreEqual(0, vm.Campanas.Count);
        }

        [TestMethod]
        public async Task EliminarCampana_SiNoSeConfirma_NoBorraNada()
        {
            ResponderALaConfirmacion(ResultadoBoton.Cancel);
            var vm = CrearViewModel();
            var campana = new CampanaWrapper(new CampanaModel { Id = 500, Producto = "44166" });
            vm.Campanas.Add(campana);

            vm.EliminarCampanaCommand.Execute(campana);
            await Task.Delay(50);

            A.CallTo(() => _service.DeleteCampana(A<int>._)).MustNotHaveHappened();
            Assert.AreEqual(1, vm.Campanas.Count);
        }

        #endregion

        #region Operaciones sobre una campaña entera

        private void ConfigurarCampanas(params ResumenCampanaModel[] resumenes)
        {
            A.CallTo(() => _service.GetNombresDeCampana())
                .Returns(Task.FromResult(resumenes.ToList()));
        }

        [TestMethod]
        public async Task Cargar_TraeLosNombresDeCampanaParaElFiltro()
        {
            ConfigurarCampanas(new ResumenCampanaModel { Campana = "Rebajas verano 2026", Filas = 2017, FilasQueViajan = 0 });
            var vm = CrearViewModel();

            vm.CargarCommand.Execute(null);
            await Task.Delay(80);

            Assert.AreEqual(1, vm.ResumenCampanas.Count);
            Assert.AreEqual(2017, vm.ResumenCampanas.Single().Filas);
        }

        // El desplegable enseña los recuentos a propósito: nadie debería cerrar ni borrar 2.017
        // filas sin ver antes el número.
        [TestMethod]
        public void ResumenCampana_SeVeConSusRecuentos()
        {
            var resumen = new ResumenCampanaModel { Campana = "Rebajas verano 2026", Filas = 2017, FilasQueViajan = 0 };

            StringAssert.Contains(resumen.Descripcion, "2017");
            StringAssert.Contains(resumen.Descripcion, "Rebajas verano 2026");
        }

        [TestMethod]
        public void OperacionesEnBloque_SinCampanaElegida_EstanDeshabilitadas()
        {
            var vm = CrearViewModel();

            Assert.IsFalse(vm.CerrarCampanaCommand.CanExecute(null));
            Assert.IsFalse(vm.BorrarCampanaCommand.CanExecute(null));
        }

        [TestMethod]
        public void OperacionesEnBloque_AlElegirCampana_SeHabilitan()
        {
            var vm = CrearViewModel();

            vm.CampanaSeleccionada = new ResumenCampanaModel { Campana = "Rebajas verano 2026", Filas = 2017 };

            Assert.IsTrue(vm.CerrarCampanaCommand.CanExecute(null));
            Assert.IsTrue(vm.BorrarCampanaCommand.CanExecute(null));
        }

        [TestMethod]
        public async Task CerrarCampana_SiSeConfirma_LlamaAlServicio()
        {
            ResponderALaConfirmacion(ResultadoBoton.OK);
            A.CallTo(() => _service.CerrarCampana(A<string>._, A<DateTime?>._))
                .Returns(Task.FromResult(new ResultadoOperacionCampanaModel { FilasAfectadas = 2017, ProductosEncolados = 0 }));
            var vm = CrearViewModel();
            vm.CampanaSeleccionada = new ResumenCampanaModel { Campana = "Rebajas verano 2026", Filas = 2017 };

            vm.CerrarCampanaCommand.Execute(null);
            await Task.Delay(80);

            A.CallTo(() => _service.CerrarCampana("Rebajas verano 2026", A<DateTime?>._)).MustHaveHappenedOnceExactly();
        }

        // Borrar 2.017 filas no puede pasar por un despiste.
        [TestMethod]
        public async Task BorrarCampana_SiNoSeConfirma_NoBorraNada()
        {
            ResponderALaConfirmacion(ResultadoBoton.Cancel);
            var vm = CrearViewModel();
            vm.CampanaSeleccionada = new ResumenCampanaModel { Campana = "Rebajas verano 2026", Filas = 2017 };

            vm.BorrarCampanaCommand.Execute(null);
            await Task.Delay(80);

            A.CallTo(() => _service.DeleteCampanaPorNombre(A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task BorrarCampana_SiSeConfirma_LlamaAlServicio()
        {
            ResponderALaConfirmacion(ResultadoBoton.OK);
            A.CallTo(() => _service.DeleteCampanaPorNombre(A<string>._))
                .Returns(Task.FromResult(new ResultadoOperacionCampanaModel { FilasAfectadas = 2017, ProductosEncolados = 0 }));
            var vm = CrearViewModel();
            vm.CampanaSeleccionada = new ResumenCampanaModel { Campana = "Rebajas verano 2026", Filas = 2017 };

            vm.BorrarCampanaCommand.Execute(null);
            await Task.Delay(80);

            A.CallTo(() => _service.DeleteCampanaPorNombre("Rebajas verano 2026")).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void Wrapper_LlevaElNombreDeCampanaIdaYVuelta()
        {
            var wrapper = new CampanaWrapper(new CampanaModel { Producto = "44166", Campana = "Black Friday 2026" });

            Assert.AreEqual("Black Friday 2026", wrapper.Campana);
            Assert.AreEqual("Black Friday 2026", wrapper.AModelo().Campana);
        }

        // Vacío = descuento de siempre, no una campaña que se llame "".
        [TestMethod]
        public void Wrapper_SinNombreDeCampana_ViajaNulo()
        {
            var wrapper = new CampanaWrapper { Producto = "44166", Campana = "   " };

            Assert.IsNull(wrapper.AModelo().Campana);
        }

        #endregion

        #region El filtro por campana

        private void ConfigurarDosCampanas()
        {
            A.CallTo(() => _service.GetNombresDeCampana()).Returns(Task.FromResult(new List<ResumenCampanaModel>
            {
                new ResumenCampanaModel { Campana = "Rebajas verano 2026", Filas = 2 },
                new ResumenCampanaModel { Campana = "Black Friday 2026", Filas = 1 }
            }));
            A.CallTo(() => _service.GetCampanas(A<bool>._, A<bool>._)).Returns(Task.FromResult(new List<CampanaModel>
            {
                new CampanaModel { Id = 1, Producto = "44166", Campana = "Rebajas verano 2026" },
                new CampanaModel { Id = 2, Producto = "44167", Campana = "Rebajas verano 2026" },
                new CampanaModel { Id = 3, Producto = "44168", Campana = "Black Friday 2026" },
                new CampanaModel { Id = 4, Producto = "44169" }   // sin campana
            }));
        }

        /// <summary>
        /// EL FALLO QUE REPORTO CARLOS (31/08/2026): elegir una campana en el desplegable no
        /// filtraba la rejilla. El boton de "Borrar campana" quedaba al lado de una lista con
        /// TODAS las filas —las de esa campana y las que no—, asi que daba miedo pulsarlo: parecia
        /// que se las iba a llevar todas por delante.
        /// </summary>
        [TestMethod]
        public async Task AlElegirCampana_LaRejillaEnsenaSoloLasFilasDeEsaCampana()
        {
            ConfigurarDosCampanas();
            var vm = CrearViewModel();
            vm.CargarCommand.Execute(null);
            await Task.Delay(80);
            Assert.AreEqual(4, vm.Campanas.Count, "Sin filtro se ven las cuatro");

            vm.CampanaSeleccionada = vm.ResumenCampanas.Single(r => r.Campana == "Rebajas verano 2026");

            Assert.AreEqual(2, vm.Campanas.Count);
            CollectionAssert.AreEquivalent(new[] { "44166", "44167" },
                vm.Campanas.Select(c => c.Producto).ToList());
        }

        [TestMethod]
        public async Task QuitarFiltro_VuelveAVerlasTodas()
        {
            ConfigurarDosCampanas();
            var vm = CrearViewModel();
            vm.CargarCommand.Execute(null);
            await Task.Delay(80);
            vm.CampanaSeleccionada = vm.ResumenCampanas.First(r => r.Campana == "Black Friday 2026");
            Assert.AreEqual(1, vm.Campanas.Count);

            vm.QuitarFiltroCampanaCommand.Execute(null);

            Assert.AreEqual(4, vm.Campanas.Count);
            Assert.IsNull(vm.CampanaSeleccionada);
        }

        [TestMethod]
        public void QuitarFiltro_SinFiltroPuesto_EstaDeshabilitado()
        {
            var vm = CrearViewModel();

            Assert.IsFalse(vm.QuitarFiltroCampanaCommand.CanExecute(null));
        }

        // Que se vea que la rejilla esta filtrada: el boton de borrar esta justo al lado.
        [TestMethod]
        public async Task ConFiltroPuesto_SeAvisaDeQueNoSeEstaViendoTodo()
        {
            ConfigurarDosCampanas();
            var vm = CrearViewModel();
            vm.CargarCommand.Execute(null);
            await Task.Delay(80);

            Assert.IsFalse(vm.HayFiltroDeCampana);
            Assert.AreEqual(string.Empty, vm.TextoDelFiltro);

            vm.CampanaSeleccionada = vm.ResumenCampanas.First(r => r.Campana == "Black Friday 2026");

            Assert.IsTrue(vm.HayFiltroDeCampana);
            StringAssert.Contains(vm.TextoDelFiltro, "Black Friday 2026");
        }

        // Una campana nueva a mano tiene que verse aunque haya filtro puesto: si no, el usuario
        // pulsa "Nueva campana" y no aparece nada.
        [TestMethod]
        public async Task NuevaCampana_ConFiltroPuesto_SeVeIgualmente()
        {
            ConfigurarDosCampanas();
            var vm = CrearViewModel();
            vm.CargarCommand.Execute(null);
            await Task.Delay(80);
            vm.CampanaSeleccionada = vm.ResumenCampanas.First(r => r.Campana == "Black Friday 2026");

            vm.NuevaCampanaCommand.Execute(null);

            Assert.AreEqual(2, vm.Campanas.Count, "La del filtro mas la nueva");
        }

        /// <summary>
        /// Tras borrar la campana entera, el filtro apuntaria a algo que ya no existe y la rejilla
        /// se quedaria vacia sin explicar por que. Se quita solo.
        /// </summary>
        [TestMethod]
        public async Task SiLaCampanaFiltradaDejaDeExistir_ElFiltroSeQuitaSolo()
        {
            ConfigurarDosCampanas();
            var vm = CrearViewModel();
            vm.CargarCommand.Execute(null);
            await Task.Delay(80);
            vm.CampanaSeleccionada = vm.ResumenCampanas.First(r => r.Campana == "Black Friday 2026");

            // Como si se hubiera borrado: ya no esta entre las que devuelve el servidor.
            A.CallTo(() => _service.GetNombresDeCampana()).Returns(Task.FromResult(new List<ResumenCampanaModel>
            {
                new ResumenCampanaModel { Campana = "Rebajas verano 2026", Filas = 2 }
            }));

            vm.CargarCommand.Execute(null);
            await Task.Delay(80);

            Assert.IsNull(vm.CampanaSeleccionada);
            Assert.AreEqual(4, vm.Campanas.Count, "Sin filtro, se ven todas otra vez");
        }

        #endregion

        #region Detalles de la rejilla

        [TestMethod]
        public void Ambito_DeUnaCampanaDeFamiliaConGrupo_LosMuestraLosDos()
        {
            var wrapper = new CampanaWrapper { Familia = "Ufaes", Grupo = "COS" };

            Assert.AreEqual("Ufaes / COS", wrapper.Ambito);
        }

        [TestMethod]
        public void Ambito_DeUnaCampanaDeProducto_EsElProducto()
        {
            Assert.AreEqual("44166", new CampanaWrapper { Producto = "44166" }.Ambito);
        }

        // El 3 ("solo público") no se puede ni elegir: lo prohíbe la base de datos porque el motor
        // de precios no mira la audiencia y le descontaría igual al profesional en el pedido.
        [TestMethod]
        public void Audiencias_NoOfrecenElSoloPublico()
        {
            var vm = CrearViewModel();

            CollectionAssert.AreEquivalent(new byte[] { 0, 1, 2 }, vm.AudienciasCampana.Select(a => a.Valor).ToList());
        }

        // Cargar una campaña del servidor no es un cambio del usuario: si quedara sucia, saldría
        // el botón de Guardar en todas las filas nada más abrir la pestaña.
        [TestMethod]
        public void Wrapper_ReciencargadoDelServidor_NoEstaSucio()
        {
            var wrapper = new CampanaWrapper(new CampanaModel { Id = 1, Producto = "44166", Descuento = 0.20M });

            Assert.IsFalse(wrapper.HaCambiado);
        }

        [TestMethod]
        public void Wrapper_AlTocarloElUsuario_QuedaSucio()
        {
            var wrapper = new CampanaWrapper(new CampanaModel { Id = 1, Producto = "44166", Descuento = 0.20M });

            wrapper.DescuentoPorcentaje = 30M;

            Assert.IsTrue(wrapper.HaCambiado);
        }

        #endregion

        #region Nesto#470: subgrupo (categoría) en la campaña

        [TestMethod]
        public void CampanaWrapper_ElComboDeCategoria_ReparteGrupoYSubgrupo()
        {
            var wrapper = new CampanaWrapper(new CampanaModel { Familia = "Maystar", Descuento = 0.15M });

            wrapper.GrupoSubgrupoClave = "COS|OUT";

            Assert.AreEqual("COS", wrapper.Grupo);
            Assert.AreEqual("OUT", wrapper.SubGrupo);
            Assert.AreEqual("Maystar / COS/OUT", wrapper.Ambito);
            Assert.IsTrue(wrapper.HaCambiado);
        }

        [TestMethod]
        public void CampanaWrapper_OpcionEnBlancoDelCombo_QuitaElSubgrupoPeroConservaElGrupo()
        {
            var wrapper = new CampanaWrapper(new CampanaModel { Familia = "Maystar", Grupo = "COS", SubGrupo = "OUT", Descuento = 0.15M });

            wrapper.GrupoSubgrupoClave = "|";

            Assert.AreEqual("COS", wrapper.Grupo, "una campaña de familia+grupo sigue siendo válida");
            Assert.IsNull(wrapper.SubGrupo);
            Assert.AreEqual("Maystar / COS", wrapper.Ambito);
        }

        [TestMethod]
        public void CampanaWrapper_ElSubgrupo_ViajaAlModeloYVuelve()
        {
            var wrapper = new CampanaWrapper(new CampanaModel { Familia = "Maystar", Grupo = "COS", SubGrupo = "OUT", Descuento = 0.15M });

            Assert.AreEqual("COS|OUT", wrapper.GrupoSubgrupoClave, "es lo que selecciona el combo al cargar");
            CampanaModel modelo = wrapper.AModelo();
            Assert.AreEqual("OUT", modelo.SubGrupo);

            wrapper.SubGrupo = "  ";
            Assert.IsNull(wrapper.AModelo().SubGrupo, "vacío viaja como null: el servidor lo trata como campaña de familia+grupo");
        }

        #endregion

        #region «Solo activas» manda también en Campañas (Carlos 03/12/26)

        // Carlos desmarcó «Solo activas» para consultar el Black Friday ya caducado (25-30/11) y la
        // pestaña Campañas no lo enseñaba: tenía su propia casilla de caducadas y no miraba la de arriba.
        private void ConfigurarBlackFridayCaducadoYUnaFutura()
        {
            DateTime hoy = DateTime.Today;
            A.CallTo(() => _service.GetNombresDeCampana()).Returns(Task.FromResult(new List<ResumenCampanaModel>
            {
                new ResumenCampanaModel { Campana = "Black Friday 2026", Filas = 2, Vigentes = 0 },
                new ResumenCampanaModel { Campana = "Navidad 2026", Filas = 1, Vigentes = 0 }
            }));
            var vigente = new CampanaModel { Id = 1, Producto = "44166", Vigente = true };
            var futura = new CampanaModel { Id = 4, Producto = "44169", Campana = "Navidad 2026",
                FechaDesde = hoy.AddDays(10), FechaHasta = hoy.AddDays(30), Vigente = false };
            var caducadas = new[]
            {
                new CampanaModel { Id = 2, Producto = "44167", Campana = "Black Friday 2026",
                    FechaDesde = hoy.AddDays(-8), FechaHasta = hoy.AddDays(-3), Vigente = false },
                new CampanaModel { Id = 3, Producto = "44168", Campana = "Black Friday 2026",
                    FechaDesde = hoy.AddDays(-8), FechaHasta = hoy.AddDays(-3), Vigente = false }
            };
            // Como la API: las futuras salen siempre; las caducadas, solo si se piden.
            A.CallTo(() => _service.GetCampanas(false, A<bool>._))
                .ReturnsLazily(() => Task.FromResult(new List<CampanaModel> { vigente, futura }));
            A.CallTo(() => _service.GetCampanas(true, A<bool>._))
                .ReturnsLazily(() => Task.FromResult(new List<CampanaModel> { vigente, futura }.Concat(caducadas).ToList()));
        }

        [TestMethod]
        public async Task SoloActivasDesmarcada_SePidenLasCaducadasYSeVenEnLaPestanaCampanas()
        {
            ConfigurarBlackFridayCaducadoYUnaFutura();
            var vm = CrearViewModel();
            await Task.Delay(80);

            vm.SoloActivas = false;
            await Task.Delay(80);

            A.CallTo(() => _service.GetCampanas(true, A<bool>._)).MustHaveHappened();
            CollectionAssert.AreEquivalent(new[] { "44166", "44167", "44168", "44169" },
                vm.Campanas.Select(c => c.Producto).ToList(), "Caducadas y futuras también");
            Assert.IsTrue(vm.Campanas.Where(c => c.Campana == "Black Friday 2026").All(c => !c.Vigente),
                "Las caducadas llegan como no vigentes: la rejilla las pinta en gris");
        }

        [TestMethod]
        public async Task SoloActivasMarcada_NiCaducadasNiFuturas()
        {
            ConfigurarBlackFridayCaducadoYUnaFutura();
            var vm = CrearViewModel();
            await Task.Delay(80);

            CollectionAssert.AreEquivalent(new[] { "44166" }, vm.Campanas.Select(c => c.Producto).ToList(),
                "Solo lo vigente hoy, como en las demás pestañas");
        }

        [TestMethod]
        public async Task SoloActivasDesmarcada_ElegirUnaCampanaCaducada_EnsenaSusFilas()
        {
            ConfigurarBlackFridayCaducadoYUnaFutura();
            var vm = CrearViewModel();
            await Task.Delay(80);
            vm.SoloActivas = false;
            await Task.Delay(80);

            vm.CampanaSeleccionada = vm.ResumenCampanas.Single(r => r.Campana == "Black Friday 2026");

            CollectionAssert.AreEquivalent(new[] { "44167", "44168" }, vm.Campanas.Select(c => c.Producto).ToList());
            Assert.IsTrue(vm.CerrarCampanaCommand.CanExecute(null));
            Assert.IsTrue(vm.BorrarCampanaCommand.CanExecute(null));
            Assert.AreEqual("Viendo solo la campaña 'Black Friday 2026'", vm.TextoDelFiltro, "Nada oculto: sin aviso");
        }

        [TestMethod]
        public async Task SoloActivasMarcada_ElegirUnaCampanaCaducada_AvisaDeQueSusFilasNoSeVen()
        {
            ConfigurarBlackFridayCaducadoYUnaFutura();
            var vm = CrearViewModel();
            await Task.Delay(80);

            vm.CampanaSeleccionada = vm.ResumenCampanas.Single(r => r.Campana == "Black Friday 2026");

            Assert.AreEqual(0, vm.Campanas.Count);
            StringAssert.Contains(vm.TextoDelFiltro, "2 filas no vigentes hoy no se ven");
            StringAssert.Contains(vm.TextoDelFiltro, "desmarque «Solo activas»");
        }

        [TestMethod]
        public async Task CerrarCampanaCaducada_VaPorNombreYRecargaConLasCaducadas()
        {
            ConfigurarBlackFridayCaducadoYUnaFutura();
            A.CallTo(() => _service.CerrarCampana(A<string>._, A<DateTime?>._))
                .Returns(Task.FromResult(new ResultadoOperacionCampanaModel { Campana = "Black Friday 2026", FilasAfectadas = 2 }));
            ResponderALaConfirmacion(ResultadoBoton.OK);
            var vm = CrearViewModel();
            await Task.Delay(80);
            vm.SoloActivas = false;
            await Task.Delay(80);
            vm.CampanaSeleccionada = vm.ResumenCampanas.Single(r => r.Campana == "Black Friday 2026");
            Fake.ClearRecordedCalls(_service);

            vm.CerrarCampanaCommand.Execute(null);
            await Task.Delay(80);

            A.CallTo(() => _service.CerrarCampana("Black Friday 2026", A<DateTime?>._)).MustHaveHappenedOnceExactly();
            A.CallTo(() => _service.GetCampanas(true, A<bool>._)).MustHaveHappenedOnceExactly();
            Assert.AreEqual(2, vm.Campanas.Count, "Sigue filtrada por la campaña y con sus filas a la vista");
        }

        [TestMethod]
        public void AvisoFilasNoVigentesOcultas_SoloConSoloActivasYFilasNoVigentes()
        {
            var campana = new ResumenCampanaModel { Campana = "X", Filas = 3, Vigentes = 2 };

            Assert.AreEqual(string.Empty, OfertasCombinadasViewModel.AvisoFilasNoVigentesOcultas(campana, soloActivas: false));
            StringAssert.Contains(OfertasCombinadasViewModel.AvisoFilasNoVigentesOcultas(campana, soloActivas: true), "1 fila no vigente");
            Assert.AreEqual(string.Empty, OfertasCombinadasViewModel.AvisoFilasNoVigentesOcultas(
                new ResumenCampanaModel { Filas = 3, Vigentes = 3 }, soloActivas: true));
        }

        #endregion
    }
}

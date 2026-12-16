using ControlesUsuario.Services;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.OfertasCombinadas.Interfaces;
using Nesto.Modulos.OfertasCombinadas.Models;
using Nesto.Modulos.OfertasCombinadas.ViewModels;
using Newtonsoft.Json;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Data;

namespace Nesto.Modulos.OfertasCombinadasTests
{
    /// <summary>
    /// «Para quién» y «En la web» de las ofertas N+M (producto y familia), 16/12/26. Contrato de la API: GET con
    /// Destinatarios (1, 2 o null) y EnLaWeb (siempre true/false en la API nueva); POST/PUT con null = no tocar y
    /// Destinatarios 0 = quitarlo; nunca se manda Audiencia.
    /// </summary>
    [TestClass]
    public class PublicoOfertaTests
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
            A.CallTo(() => _service.GetNombresDeCampana())
                .Returns(Task.FromResult(new List<ResumenCampanaModel>()));
            A.CallTo(() => _service.GetOfertasProducto(A<bool>._))
                .Returns(Task.FromResult(new List<OfertaProductoModel>()));
            A.CallTo(() => _service.PuedeMarcarAcumulable()).Returns(Task.FromResult(true));
            A.CallTo(() => _dialogService.ShowConfirmationAnswer(A<string>._, A<string>._)).Returns(true);
            // El PUT devuelve lo que se ha mandado, como la API nueva (con EnLaWeb siempre).
            A.CallTo(() => _service.UpdateOfertaProducto(A<int>._, A<OfertaProductoModel>._)).ReturnsLazily((int n, OfertaProductoModel m) => Eco(n, m));
        }

        /// <summary>El PUT de la API nueva: devuelve la oferta con lo mandado (EnLaWeb siempre viene).</summary>
        private static Task<OfertaProductoModel> Eco(int n, OfertaProductoModel m) => Task.FromResult(new OfertaProductoModel
        {
            NOrden = n, Producto = m.Producto, CantidadConPrecio = m.CantidadConPrecio, CantidadRegalo = m.CantidadRegalo,
            Destinatarios = m.Destinatarios == 0 ? null : m.Destinatarios, EnLaWeb = m.EnLaWeb ?? false
        });

        private static OfertaProductoModel Oferta(int nOrden, string producto, byte? destinatarios = null, bool? enLaWeb = false, bool denegar = false) =>
            new OfertaProductoModel
            {
                NOrden = nOrden, Producto = producto, CantidadConPrecio = 6, CantidadRegalo = 1,
                Destinatarios = destinatarios, EnLaWeb = enLaWeb, Denegar = denegar, Vigente = true
            };

        private async Task<OfertasCombinadasViewModel> ViewModelConOfertas(params OfertaProductoModel[] ofertas)
        {
            A.CallTo(() => _service.GetOfertasProducto(A<bool>._)).Returns(Task.FromResult(ofertas.ToList()));
            var vm = new OfertasCombinadasViewModel(_service, _configuracion, _dialogService, _servicioProducto);
            await Task.Delay(100);
            return vm;
        }

        #region Lo que llega del GET

        [TestMethod]
        public void Modelo_LeeDestinatariosYEnLaWebDelJson()
        {
            var modelo = JsonConvert.DeserializeObject<OfertaProductoModel>(
                "{\"NOrden\":792,\"Producto\":\"44724\",\"Audiencia\":1,\"Destinatarios\":1,\"EnLaWeb\":true}");

            var oferta = new OfertaProductoWrapper(modelo);

            Assert.IsTrue(oferta.Publico.Disponible);
            Assert.AreEqual(PublicoOferta.SOLO_PROFESIONALES, oferta.Publico.Destinatarios);
            Assert.IsTrue(oferta.Publico.EnLaWeb);
            Assert.IsFalse(oferta.HaCambiado);
        }

        [TestMethod]
        public void Modelo_DestinatariosNull_EsSinElegirPeroLaApiLoAdmite()
        {
            var modelo = JsonConvert.DeserializeObject<OfertaProductoModel>(
                "{\"NOrden\":792,\"Producto\":\"44724\",\"Destinatarios\":null,\"EnLaWeb\":false}");

            var oferta = new OfertaProductoWrapper(modelo);

            Assert.IsTrue(oferta.Publico.Disponible, "null en Destinatarios es «sin elegir», no «la API no lo manda»");
            Assert.AreEqual(PublicoOferta.SIN_ELEGIR, oferta.Publico.Destinatarios);
            Assert.IsTrue(oferta.Publico.PuedeElegirDestinatarios);
        }

        [TestMethod]
        public void ApiAnterior_SinLosCampos_ColumnasDesactivadasYNoSeMandaNada()
        {
            var modelo = JsonConvert.DeserializeObject<OfertaProductoModel>(
                "{\"NOrden\":792,\"Producto\":\"44724\",\"CantidadConPrecio\":6,\"CantidadRegalo\":1}");
            var oferta = new OfertaProductoWrapper(modelo);

            oferta.Publico.Destinatarios = PublicoOferta.SOLO_PROFESIONALES;
            oferta.Publico.EnLaWeb = true;

            Assert.IsFalse(oferta.Publico.Disponible);
            Assert.IsFalse(oferta.Publico.PuedeElegirDestinatarios);
            Assert.IsFalse(oferta.Publico.PuedeMarcarEnLaWeb);
            Assert.AreEqual(PublicoOferta.SIN_ELEGIR, oferta.Publico.Destinatarios);
            Assert.IsFalse(oferta.HaCambiado);
            string json = JsonConvert.SerializeObject(oferta.AModelo());
            StringAssert.DoesNotMatch(json, new System.Text.RegularExpressions.Regex("Destinatarios|EnLaWeb|Audiencia"));
        }

        [TestMethod]
        public async Task ApiAnterior_LaVentanaLoSabeYNoDejaAplicarEnBloque()
        {
            var vm = await ViewModelConOfertas(Oferta(800, "45929", enLaWeb: null));
            vm.PublicoProducto.BloqueDestinatarios = PublicoOferta.SOLO_PROFESIONALES;

            vm.AplicarPublicoProductoCommand.Execute(new ArrayList(vm.OfertasProducto.ToList()));
            await Task.Delay(50);

            Assert.IsFalse(vm.ApiConDestinatarios);
            A.CallTo(() => _service.UpdateOfertaProducto(A<int>._, A<OfertaProductoModel>._)).MustNotHaveHappened();
            A.CallTo(() => _dialogService.ShowError(TextosPublicoOferta.TOOLTIP_API_ANTERIOR)).MustHaveHappened();
        }

        #endregion

        #region Lo que se manda

        [TestMethod]
        public void SinTocar_NoSeMandanNiDestinatariosNiEnLaWebNiAudiencia()
        {
            var oferta = new OfertaProductoWrapper(Oferta(800, "45929", PublicoOferta.SOLO_PROFESIONALES, true));
            oferta.CantidadRegalo = 2;

            OfertaProductoModel modelo = oferta.AModelo();
            string json = JsonConvert.SerializeObject(modelo);

            Assert.IsNull(modelo.Destinatarios);
            Assert.IsNull(modelo.EnLaWeb);
            Assert.IsFalse(json.Contains("Destinatarios"), json);
            Assert.IsFalse(json.Contains("EnLaWeb"), json);
            Assert.IsFalse(json.Contains("Audiencia"), json);
        }

        [TestMethod]
        public async Task Guardar_OtraColumna_MandaNullEnLosDos()
        {
            var vm = await ViewModelConOfertas(Oferta(800, "45929", PublicoOferta.PROFESIONALES_Y_PUBLICO, true));
            OfertaProductoModel enviado = null;
            A.CallTo(() => _service.UpdateOfertaProducto(800, A<OfertaProductoModel>._))
                .Invokes((int _, OfertaProductoModel m) => enviado = m).ReturnsLazily((int n, OfertaProductoModel m) => Eco(n, m));
            OfertaProductoWrapper oferta = vm.OfertasProducto.Single();
            oferta.CantidadRegalo = 2;

            vm.GuardarOfertaProductoCommand.Execute(oferta);
            await Task.Delay(50);

            Assert.IsNotNull(enviado);
            Assert.IsNull(enviado.Destinatarios);
            Assert.IsNull(enviado.EnLaWeb);
        }

        [TestMethod]
        public void ElegirParaQuien_MandaSoloEseYMarcaCambios()
        {
            var oferta = new OfertaProductoWrapper(Oferta(800, "45929"));

            oferta.Publico.Destinatarios = PublicoOferta.SOLO_PROFESIONALES;

            Assert.IsTrue(oferta.HaCambiado);
            Assert.AreEqual((byte?)1, oferta.AModelo().Destinatarios);
            Assert.IsNull(oferta.AModelo().EnLaWeb, "La web no se ha tocado: no tocar");
        }

        [TestMethod]
        public void ElegirParaQuienYWeb_MandaLosDos()
        {
            var oferta = new OfertaProductoWrapper(Oferta(800, "45929"));

            oferta.Publico.Destinatarios = PublicoOferta.PROFESIONALES_Y_PUBLICO;
            oferta.Publico.EnLaWeb = true;

            Assert.AreEqual((byte?)2, oferta.AModelo().Destinatarios);
            Assert.AreEqual(true, oferta.AModelo().EnLaWeb);
        }

        [TestMethod]
        public void QuitarParaQuien_MandaCeroYDesmarcaLaWeb()
        {
            var oferta = new OfertaProductoWrapper(Oferta(800, "45929", PublicoOferta.SOLO_PROFESIONALES, true));

            oferta.Publico.Destinatarios = PublicoOferta.SIN_ELEGIR;

            Assert.IsFalse(oferta.Publico.EnLaWeb);
            Assert.AreEqual((byte?)0, oferta.AModelo().Destinatarios, "0 = quitarlo");
            Assert.AreEqual(false, oferta.AModelo().EnLaWeb);
        }

        [TestMethod]
        public void VolverAlValorGuardado_NoMandaNada()
        {
            var oferta = new OfertaProductoWrapper(Oferta(800, "45929", PublicoOferta.SOLO_PROFESIONALES, false));

            oferta.Publico.Destinatarios = PublicoOferta.PROFESIONALES_Y_PUBLICO;
            oferta.Publico.Destinatarios = PublicoOferta.SOLO_PROFESIONALES;

            Assert.IsNull(oferta.AModelo().Destinatarios);
            Assert.IsNull(oferta.AModelo().EnLaWeb);
        }

        [TestMethod]
        public void OfertaNueva_ConApiNueva_SinTocarMandaNull()
        {
            var oferta = new OfertaProductoWrapper { Producto = "45929", CantidadConPrecio = 6, CantidadRegalo = 1 };
            oferta.Publico.Nueva(apiLoAdmite: true);

            Assert.IsTrue(oferta.Publico.PuedeElegirDestinatarios);
            Assert.IsNull(oferta.AModelo().Destinatarios);
            Assert.IsNull(oferta.AModelo().EnLaWeb);
        }

        #endregion

        #region Reglas de la web y la denegación

        [TestMethod]
        public void EnLaWeb_SinParaQuien_NoSeMarcaYLoDice()
        {
            var oferta = new OfertaProductoWrapper(Oferta(800, "45929"));

            oferta.Publico.EnLaWeb = true;

            Assert.IsFalse(oferta.Publico.EnLaWeb);
            Assert.IsFalse(oferta.Publico.PuedeMarcarEnLaWeb);
            Assert.AreEqual(TextosPublicoOferta.TOOLTIP_WEB_SIN_DESTINATARIOS, oferta.Publico.TooltipEnLaWeb);
            Assert.IsFalse(oferta.HaCambiado);
        }

        [TestMethod]
        public void Denegar_QuitaParaQuienYWebYLasDesactiva()
        {
            var oferta = new OfertaProductoWrapper(Oferta(800, "45929", PublicoOferta.SOLO_PROFESIONALES, true));

            oferta.Denegar = true;

            Assert.AreEqual(PublicoOferta.SIN_ELEGIR, oferta.Publico.Destinatarios);
            Assert.IsFalse(oferta.Publico.EnLaWeb);
            Assert.IsFalse(oferta.Publico.PuedeElegirDestinatarios);
            Assert.IsFalse(oferta.Publico.PuedeMarcarEnLaWeb);
            Assert.AreEqual(TextosPublicoOferta.TOOLTIP_DENEGADA, oferta.Publico.TooltipDestinatarios);
            OfertaProductoModel modelo = oferta.AModelo();
            Assert.AreEqual((byte?)0, modelo.Destinatarios);
            Assert.AreEqual(false, modelo.EnLaWeb);

            oferta.Publico.Destinatarios = PublicoOferta.SOLO_PROFESIONALES;
            Assert.AreEqual(PublicoOferta.SIN_ELEGIR, oferta.Publico.Destinatarios, "Con «Denegar» no se puede elegir");
        }

        [TestMethod]
        public void Denegar_SinNadaGuardado_NoMandaNada()
        {
            var oferta = new OfertaProductoWrapper(Oferta(800, "45929"));

            oferta.Denegar = true;

            Assert.IsNull(oferta.AModelo().Destinatarios);
            Assert.IsNull(oferta.AModelo().EnLaWeb);
        }

        [TestMethod]
        public void DenegacionDelServidor_LlegaDesactivada()
        {
            var oferta = new OfertaProductoWrapper(Oferta(800, "45929", denegar: true));

            Assert.IsTrue(oferta.Publico.Disponible);
            Assert.IsFalse(oferta.Publico.PuedeElegirDestinatarios);
            Assert.IsFalse(oferta.Publico.PuedeMarcarEnLaWeb);
        }

        [TestMethod]
        public void Familia_MismaRegla()
        {
            var familia = new OfertaPermitidaFamiliaWrapper(new OfertaPermitidaFamiliaModel
            {
                NOrden = 50, Familia = "Lisap", CantidadConPrecio = 6, CantidadRegalo = 1,
                Destinatarios = PublicoOferta.SOLO_PROFESIONALES, EnLaWeb = true
            });
            Assert.IsNull(familia.CrearModeloGuardado("1").Destinatarios, "Sin tocar: null");
            Assert.IsNull(familia.CrearModeloGuardado("1").EnLaWeb);

            familia.Denegar = true;

            OfertaPermitidaFamiliaCreateModel modelo = familia.CrearModeloGuardado("1");
            Assert.AreEqual((byte?)0, modelo.Destinatarios);
            Assert.AreEqual(false, modelo.EnLaWeb);
            Assert.IsFalse(familia.Publico.PuedeElegirDestinatarios);
            Assert.IsFalse(JsonConvert.SerializeObject(modelo).Contains("Audiencia"));
        }

        [TestMethod]
        public void Familia_ApiAnterior_NoMandaLosCampos()
        {
            var familia = new OfertaPermitidaFamiliaWrapper(JsonConvert.DeserializeObject<OfertaPermitidaFamiliaModel>(
                "{\"NOrden\":50,\"Familia\":\"Lisap\",\"CantidadConPrecio\":6,\"CantidadRegalo\":1}"));

            familia.Publico.Destinatarios = PublicoOferta.SOLO_PROFESIONALES;

            string json = JsonConvert.SerializeObject(familia.CrearModeloGuardado("1"));
            Assert.IsFalse(json.Contains("Destinatarios"), json);
            Assert.IsFalse(json.Contains("EnLaWeb"), json);
        }

        [TestMethod]
        public async Task Guardar_WebSinParaQuien_NoLlamaALaApi()
        {
            var vm = await ViewModelConOfertas(Oferta(800, "45929"));
            OfertaProductoWrapper oferta = vm.OfertasProducto.Single();
            // No se puede marcar en pantalla; aquí se fuerza con un dato raro del servidor para probar la red.
            oferta.ActualizarDesdeServidor(new OfertaProductoModel { NOrden = 800, Producto = "45929", CantidadConPrecio = 6, CantidadRegalo = 1, EnLaWeb = true });
            oferta.CantidadRegalo = 2;

            vm.GuardarOfertaProductoCommand.Execute(oferta);
            await Task.Delay(50);

            A.CallTo(() => _dialogService.ShowError(TextosPublicoOferta.TOOLTIP_WEB_SIN_DESTINATARIOS)).MustHaveHappened();
            A.CallTo(() => _service.UpdateOfertaProducto(A<int>._, A<OfertaProductoModel>._)).MustNotHaveHappened();
        }

        #endregion

        #region Varias filas a la vez

        [TestMethod]
        public async Task Bloque_TresFilasConUnFalloEnMedio_GuardaLasOtrasYDiceCualFalla()
        {
            var vm = await ViewModelConOfertas(Oferta(801, "10001"), Oferta(802, "10002"), Oferta(803, "10003"));
            var enviados = new List<(int, OfertaProductoModel)>();
            A.CallTo(() => _service.UpdateOfertaProducto(A<int>._, A<OfertaProductoModel>._))
                .Invokes((int n, OfertaProductoModel m) => enviados.Add((n, m))).ReturnsLazily((int n, OfertaProductoModel m) => Eco(n, m));
            A.CallTo(() => _service.UpdateOfertaProducto(802, A<OfertaProductoModel>._))
                .Invokes((int n, OfertaProductoModel m) => enviados.Add((n, m)))
                .Throws(new Exception("Error: La oferta no existe."));
            string error = null;
            A.CallTo(() => _dialogService.ShowError(A<string>._)).Invokes((string m) => error = m);
            vm.PublicoProducto.BloqueDestinatarios = PublicoOferta.SOLO_PROFESIONALES;
            vm.PublicoProducto.BloqueEnLaWeb = 1;

            vm.AplicarPublicoProductoCommand.Execute(new ArrayList(vm.OfertasProducto.ToList()));
            await Task.Delay(100);

            Assert.AreEqual(3, enviados.Count, "Cada fila por su PUT, sin parar en la que falla");
            Assert.IsTrue(enviados.All(e => e.Item2.Destinatarios == 1 && e.Item2.EnLaWeb == true));
            OfertaProductoWrapper primera = vm.OfertasProducto.Single(o => o.NOrden == 801);
            OfertaProductoWrapper fallida = vm.OfertasProducto.Single(o => o.NOrden == 802);
            OfertaProductoWrapper tercera = vm.OfertasProducto.Single(o => o.NOrden == 803);
            Assert.AreEqual(PublicoOferta.SOLO_PROFESIONALES, primera.Publico.Destinatarios);
            Assert.IsTrue(tercera.Publico.EnLaWeb);
            Assert.IsFalse(primera.HaCambiado);
            Assert.AreEqual(PublicoOferta.SIN_ELEGIR, fallida.Publico.Destinatarios, "La que falla vuelve a lo que tenía");
            Assert.IsFalse(fallida.Publico.EnLaWeb);
            Assert.IsFalse(fallida.HaCambiado);
            Assert.IsNotNull(error);
            StringAssert.Contains(error, "Se han guardado 2 ofertas.");
            StringAssert.Contains(error, "producto 10002 6+1: La oferta no existe.");
        }

        [TestMethod]
        public async Task Bloque_DejaComoEstanLasDenegadasYLasQueTienenOtrosCambios()
        {
            var vm = await ViewModelConOfertas(Oferta(801, "10001"), Oferta(802, "10002", denegar: true), Oferta(803, "10003"));
            vm.OfertasProducto.Single(o => o.NOrden == 803).CantidadRegalo = 3;
            string error = null;
            A.CallTo(() => _dialogService.ShowError(A<string>._)).Invokes((string m) => error = m);
            vm.PublicoProducto.BloqueDestinatarios = PublicoOferta.PROFESIONALES_Y_PUBLICO;

            vm.AplicarPublicoProductoCommand.Execute(new ArrayList(vm.OfertasProducto.ToList()));
            await Task.Delay(100);

            A.CallTo(() => _service.UpdateOfertaProducto(801, A<OfertaProductoModel>._)).MustHaveHappenedOnceExactly();
            A.CallTo(() => _service.UpdateOfertaProducto(802, A<OfertaProductoModel>._)).MustNotHaveHappened();
            A.CallTo(() => _service.UpdateOfertaProducto(803, A<OfertaProductoModel>._)).MustNotHaveHappened();
            StringAssert.Contains(error, "producto 10002 6+1: es una denegación");
            StringAssert.Contains(error, "producto 10003 6+3: tiene otros cambios sin guardar");
        }

        [TestMethod]
        public async Task Bloque_SoloWeb_LasQueNoTienenParaQuienFallanSinLlamar()
        {
            var vm = await ViewModelConOfertas(Oferta(801, "10001", PublicoOferta.SOLO_PROFESIONALES), Oferta(802, "10002"));
            string error = null;
            A.CallTo(() => _dialogService.ShowError(A<string>._)).Invokes((string m) => error = m);
            vm.PublicoProducto.BloqueEnLaWeb = 1;

            vm.AplicarPublicoProductoCommand.Execute(new ArrayList(vm.OfertasProducto.ToList()));
            await Task.Delay(100);

            A.CallTo(() => _service.UpdateOfertaProducto(801, A<OfertaProductoModel>.That.Matches(m => m.EnLaWeb == true && m.Destinatarios == null)))
                .MustHaveHappenedOnceExactly();
            A.CallTo(() => _service.UpdateOfertaProducto(802, A<OfertaProductoModel>._)).MustNotHaveHappened();
            StringAssert.Contains(error, "producto 10002 6+1: " + TextosPublicoOferta.TOOLTIP_WEB_SIN_DESTINATARIOS);
            Assert.IsFalse(vm.OfertasProducto.Single(o => o.NOrden == 802).HaCambiado);
        }

        [TestMethod]
        public async Task Bloque_SinElegirYEnLaWeb_SeRechazaAntesDeTocarNada()
        {
            var vm = await ViewModelConOfertas(Oferta(801, "10001"));
            vm.PublicoProducto.BloqueDestinatarios = PublicoOferta.SIN_ELEGIR;
            vm.PublicoProducto.BloqueEnLaWeb = 1;

            vm.AplicarPublicoProductoCommand.Execute(new ArrayList(vm.OfertasProducto.ToList()));
            await Task.Delay(50);

            A.CallTo(() => _dialogService.ShowError(TextosPublicoOferta.TOOLTIP_WEB_SIN_DESTINATARIOS)).MustHaveHappened();
            A.CallTo(() => _dialogService.ShowConfirmationAnswer(A<string>._, A<string>._)).MustNotHaveHappened();
            A.CallTo(() => _service.UpdateOfertaProducto(A<int>._, A<OfertaProductoModel>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Bloque_SinSeleccion_LoDice()
        {
            var vm = await ViewModelConOfertas(Oferta(801, "10001"));
            vm.PublicoProducto.BloqueDestinatarios = PublicoOferta.SOLO_PROFESIONALES;

            vm.AplicarPublicoProductoCommand.Execute(new ArrayList());
            await Task.Delay(50);

            A.CallTo(() => _dialogService.ShowError(OfertasCombinadasViewModel.ERROR_BLOQUE_SIN_FILAS)).MustHaveHappened();
        }

        [TestMethod]
        public async Task Bloque_TodoBien_AvisaSinError()
        {
            var vm = await ViewModelConOfertas(Oferta(801, "10001"), Oferta(802, "10002", PublicoOferta.SOLO_PROFESIONALES));
            vm.PublicoProducto.BloqueDestinatarios = PublicoOferta.SOLO_PROFESIONALES;

            vm.AplicarPublicoProductoCommand.Execute(new ArrayList(vm.OfertasProducto.ToList()));
            await Task.Delay(100);

            A.CallTo(() => _service.UpdateOfertaProducto(801, A<OfertaProductoModel>._)).MustHaveHappenedOnceExactly();
            A.CallTo(() => _service.UpdateOfertaProducto(802, A<OfertaProductoModel>._)).MustNotHaveHappened();
            A.CallTo(() => _dialogService.ShowNotification("Para las seleccionadas", "Se ha guardado 1 oferta. 1 ya estaba así."))
                .MustHaveHappened();
            A.CallTo(() => _dialogService.ShowError(A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Bloque_Familia_VaPorSuPut()
        {
            A.CallTo(() => _service.GetOfertasPermitidasFamilia(A<string>._)).Returns(Task.FromResult(new List<OfertaPermitidaFamiliaModel>
            {
                new OfertaPermitidaFamiliaModel { NOrden = 50, Familia = "Lisap", CantidadConPrecio = 6, CantidadRegalo = 1, EnLaWeb = false }
            }));
            A.CallTo(() => _service.UpdateOfertaPermitidaFamilia(A<int>._, A<OfertaPermitidaFamiliaCreateModel>._))
                .ReturnsLazily((int n, OfertaPermitidaFamiliaCreateModel m) => Task.FromResult(new OfertaPermitidaFamiliaModel
                {
                    NOrden = n, Familia = m.Familia, CantidadConPrecio = 6, CantidadRegalo = 1, Destinatarios = m.Destinatarios, EnLaWeb = m.EnLaWeb ?? false
                }));
            var vm = new OfertasCombinadasViewModel(_service, _configuracion, _dialogService, _servicioProducto);
            await Task.Delay(100);
            vm.PublicoFamilia.BloqueDestinatarios = PublicoOferta.PROFESIONALES_Y_PUBLICO;
            vm.PublicoFamilia.BloqueEnLaWeb = 1;

            vm.AplicarPublicoFamiliaCommand.Execute(new ArrayList(vm.OfertasFamilia.ToList()));
            await Task.Delay(100);

            A.CallTo(() => _service.UpdateOfertaPermitidaFamilia(50,
                A<OfertaPermitidaFamiliaCreateModel>.That.Matches(m => m.Destinatarios == 2 && m.EnLaWeb == true))).MustHaveHappenedOnceExactly();
            // En bloque no se pregunta si avisar a los vendedores: no es una oferta nueva.
            A.CallTo(() => _service.InformarVendedores(A<string>._, A<int>._, A<bool>._)).MustNotHaveHappened();
            Assert.IsTrue(vm.OfertasFamilia.Single().Publico.EnLaWeb);
        }

        #endregion

        #region Filtro

        [TestMethod]
        public void Filtro_PorParaQuienYWeb()
        {
            var controles = new ControlesPublicoRejilla { FiltroDestinatarios = PublicoOferta.SOLO_PROFESIONALES, FiltroEnLaWeb = 1 };
            var enLaWeb = new OfertaProductoWrapper(Oferta(1, "1", PublicoOferta.SOLO_PROFESIONALES, true)).Publico;
            var fuera = new OfertaProductoWrapper(Oferta(2, "2", PublicoOferta.SOLO_PROFESIONALES, false)).Publico;
            var sinElegir = new OfertaProductoWrapper(Oferta(3, "3")).Publico;

            Assert.IsTrue(controles.Coincide(enLaWeb));
            Assert.IsFalse(controles.Coincide(fuera));
            Assert.IsFalse(controles.Coincide(sinElegir));

            controles.FiltroDestinatarios = PublicoOferta.SIN_ELEGIR;
            controles.FiltroEnLaWeb = OpcionPublicoOferta.NINGUNA;
            Assert.IsTrue(controles.Coincide(sinElegir));
            Assert.IsTrue(controles.HayFiltro);
        }

        [TestMethod]
        public void Filtro_JuntoConElDeTexto()
        {
            var ofertas = new ObservableCollection<OfertaProductoWrapper>
            {
                new OfertaProductoWrapper(Oferta(1, "10001", PublicoOferta.SOLO_PROFESIONALES)),
                new OfertaProductoWrapper(Oferta(2, "10002")),
                new OfertaProductoWrapper(Oferta(3, "20003", PublicoOferta.SOLO_PROFESIONALES))
            };
            var controles = new ControlesPublicoRejilla { FiltroDestinatarios = PublicoOferta.SOLO_PROFESIONALES };

            OfertasCombinadasViewModel.AplicarFiltro(ofertas, "1000", OfertasCombinadasViewModel.CoincideOfertaProducto,
                f => controles.Coincide(f.Publico));

            Assert.AreEqual(1, CollectionViewSource.GetDefaultView(ofertas).Cast<object>().Count());
        }

        #endregion
    }
}

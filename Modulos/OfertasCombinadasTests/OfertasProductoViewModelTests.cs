using ControlesUsuario.Dialogs;
using ControlesUsuario.Services;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.OfertasCombinadas.Interfaces;
using Nesto.Modulos.OfertasCombinadas.Models;
using Nesto.Modulos.OfertasCombinadas.ViewModels;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nesto.Modulos.OfertasCombinadasTests
{
    /// <summary>
    /// Pestaña de ofertas de producto (los "6+2"). Nace de una petición por correo del 31/08/2026
    /// —poner el 6+2 del producto 44724—: hasta entonces solo se metían desde Nesto viejo, donde
    /// NO se les puede poner fecha, así que apagar una oferta era borrar la fila y acordarse.
    ///
    /// Las de un cliente concreto no se gestionan aquí: van en la ficha de ese cliente.
    /// </summary>
    [TestClass]
    public class OfertasProductoViewModelTests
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
            A.CallTo(() => _service.PuedeMarcarAcumulable())
                .Returns(Task.FromResult(true));
        }

        private OfertasCombinadasViewModel CrearViewModel()
        {
            return new OfertasCombinadasViewModel(_service, _configuracion, _dialogService, _servicioProducto);
        }

        private void ResponderALaConfirmacion(ResultadoBoton respuesta)
        {
            A.CallTo(() => _dialogService.ShowConfirmationAnswer(A<string>._, A<string>._))
                .Returns(respuesta == ResultadoBoton.OK);
        }

        /// <summary>
        /// El 6+2 sale puesto de serie: es con diferencia la oferta más común, y es exactamente la
        /// que pedía el correo que originó esta pestaña.
        /// </summary>
        [TestMethod]
        public void NuevaOferta_SalePreparadaComoSeisMasDos()
        {
            var vm = CrearViewModel();

            vm.NuevaOfertaProductoCommand.Execute(null);

            OfertaProductoWrapper nueva = vm.OfertasProducto.Single();
            Assert.AreEqual(6, nueva.CantidadConPrecio);
            Assert.AreEqual(2, nueva.CantidadRegalo);
            Assert.AreEqual("6+2", nueva.Resumen);
            Assert.AreEqual(0, nueva.NOrden);
        }

        [TestMethod]
        public void Resumen_SeLeeComoLaGenteLoDice()
        {
            var wrapper = new OfertaProductoWrapper { CantidadConPrecio = 3, CantidadRegalo = 1 };

            Assert.AreEqual("3+1", wrapper.Resumen);
        }

        [TestMethod]
        public async Task Cargar_TraeLasOfertasDelServicio()
        {
            A.CallTo(() => _service.GetOfertasProducto(A<bool>._))
                .Returns(Task.FromResult(new List<OfertaProductoModel>
                {
                    new OfertaProductoModel { NOrden = 792, Producto = "44724", ProductoNombre = "SERUM LEVEL LASH",
                                              CantidadConPrecio = 6, CantidadRegalo = 2, Vigente = true }
                }));
            var vm = CrearViewModel();

            vm.CargarCommand.Execute(null);
            await Task.Delay(80);

            OfertaProductoWrapper oferta = vm.OfertasProducto.Single();
            Assert.AreEqual("44724", oferta.Producto);
            Assert.AreEqual("SERUM LEVEL LASH", oferta.ProductoNombre);
            Assert.IsTrue(oferta.Vigente);
        }

        // Por defecto solo las vivas: si no, las del año pasado taparían las que están corriendo.
        [TestMethod]
        public async Task PorDefecto_NoSePidenLasCaducadas()
        {
            var vm = CrearViewModel();
            await Task.Delay(80);

            Assert.IsTrue(vm.SoloActivas);
            A.CallTo(() => _service.GetOfertasProducto(false)).MustHaveHappened();
            A.CallTo(() => _service.GetOfertasProducto(true)).MustNotHaveHappened();
        }

        // Carlos 03/12/26: «Solo activas» es la única casilla; desmarcada, esta pestaña pide también las caducadas.
        [TestMethod]
        public async Task SoloActivasDesmarcada_SePidenLasCaducadas()
        {
            var vm = CrearViewModel();
            await Task.Delay(80);

            vm.SoloActivas = false;
            await Task.Delay(80);

            A.CallTo(() => _service.GetOfertasProducto(true)).MustHaveHappened();
        }

        [TestMethod]
        public async Task Guardar_SinProducto_NiSiquieraLlamaAlServicio()
        {
            var vm = CrearViewModel();
            var oferta = new OfertaProductoWrapper { CantidadConPrecio = 6, CantidadRegalo = 2 };

            vm.GuardarOfertaProductoCommand.Execute(oferta);
            await Task.Delay(50);

            A.CallTo(() => _service.CreateOfertaProducto(A<OfertaProductoModel>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Guardar_ConCantidadesACero_NiSiquieraLlamaAlServicio()
        {
            var vm = CrearViewModel();
            var oferta = new OfertaProductoWrapper { Producto = "44724", CantidadConPrecio = 6, CantidadRegalo = 0 };

            vm.GuardarOfertaProductoCommand.Execute(oferta);
            await Task.Delay(50);

            A.CallTo(() => _service.CreateOfertaProducto(A<OfertaProductoModel>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Guardar_Nueva_CreaYSeQuedaConLoQueDevuelveElServidor()
        {
            A.CallTo(() => _service.CreateOfertaProducto(A<OfertaProductoModel>._))
                .Returns(Task.FromResult(new OfertaProductoModel
                {
                    NOrden = 792, Producto = "44724", ProductoNombre = "SERUM LEVEL LASH",
                    CantidadConPrecio = 6, CantidadRegalo = 2, Vigente = true
                }));
            var vm = CrearViewModel();
            var oferta = new OfertaProductoWrapper { Producto = "44724", CantidadConPrecio = 6, CantidadRegalo = 2 };

            vm.GuardarOfertaProductoCommand.Execute(oferta);
            await Task.Delay(50);

            A.CallTo(() => _service.CreateOfertaProducto(A<OfertaProductoModel>._)).MustHaveHappenedOnceExactly();
            Assert.AreEqual(792, oferta.NOrden);
            Assert.AreEqual("SERUM LEVEL LASH", oferta.ProductoNombre, "El nombre lo resuelve el servidor");
            Assert.IsFalse(oferta.HaCambiado, "Recien guardada no puede quedar marcada como sucia");
        }

        [TestMethod]
        public async Task Guardar_Existente_ActualizaEnVezDeCrear()
        {
            A.CallTo(() => _service.UpdateOfertaProducto(A<int>._, A<OfertaProductoModel>._))
                .Returns(Task.FromResult(new OfertaProductoModel { NOrden = 792, Producto = "44724" }));
            var vm = CrearViewModel();
            var oferta = new OfertaProductoWrapper(new OfertaProductoModel
            {
                NOrden = 792, Producto = "44724", CantidadConPrecio = 6, CantidadRegalo = 2
            });
            oferta.CantidadRegalo = 3;

            vm.GuardarOfertaProductoCommand.Execute(oferta);
            await Task.Delay(50);

            A.CallTo(() => _service.UpdateOfertaProducto(792, A<OfertaProductoModel>._)).MustHaveHappenedOnceExactly();
            A.CallTo(() => _service.CreateOfertaProducto(A<OfertaProductoModel>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Eliminar_SinGuardar_LaQuitaSinLlamarAlServicio()
        {
            var vm = CrearViewModel();
            vm.NuevaOfertaProductoCommand.Execute(null);

            vm.EliminarOfertaProductoCommand.Execute(vm.OfertasProducto.Single());
            await Task.Delay(50);

            Assert.AreEqual(0, vm.OfertasProducto.Count);
            A.CallTo(() => _service.DeleteOfertaProducto(A<int>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Eliminar_SiNoSeConfirma_NoBorraNada()
        {
            ResponderALaConfirmacion(ResultadoBoton.Cancel);
            var vm = CrearViewModel();
            var oferta = new OfertaProductoWrapper(new OfertaProductoModel { NOrden = 792, Producto = "44724" });
            vm.OfertasProducto.Add(oferta);

            vm.EliminarOfertaProductoCommand.Execute(oferta);
            await Task.Delay(50);

            A.CallTo(() => _service.DeleteOfertaProducto(A<int>._)).MustNotHaveHappened();
            Assert.AreEqual(1, vm.OfertasProducto.Count);
        }

        [TestMethod]
        public async Task Eliminar_SiSeConfirma_BorraYLaQuitaDeLaLista()
        {
            ResponderALaConfirmacion(ResultadoBoton.OK);
            var vm = CrearViewModel();
            var oferta = new OfertaProductoWrapper(new OfertaProductoModel { NOrden = 792, Producto = "44724" });
            vm.OfertasProducto.Add(oferta);

            vm.EliminarOfertaProductoCommand.Execute(oferta);
            await Task.Delay(50);

            A.CallTo(() => _service.DeleteOfertaProducto(792)).MustHaveHappenedOnceExactly();
            Assert.AreEqual(0, vm.OfertasProducto.Count);
        }

        // Cargar del servidor no es un cambio del usuario: si quedara sucia, saldría el botón de
        // Guardar en todas las filas nada más abrir la pestaña.
        [TestMethod]
        public void Wrapper_ReciencargadoDelServidor_NoEstaSucio()
        {
            var wrapper = new OfertaProductoWrapper(new OfertaProductoModel { NOrden = 792, Producto = "44724" });

            Assert.IsFalse(wrapper.HaCambiado);
        }

        [TestMethod]
        public void Wrapper_AlTocarloElUsuario_QuedaSucio()
        {
            var wrapper = new OfertaProductoWrapper(new OfertaProductoModel { NOrden = 792, Producto = "44724" });

            wrapper.CantidadRegalo = 3;

            Assert.IsTrue(wrapper.HaCambiado);
        }

        // El filtro vacío viaja como nulo: "" no es un filtro, es la ausencia de filtro.
        [TestMethod]
        public void Wrapper_FiltroVacio_ViajaNulo()
        {
            var wrapper = new OfertaProductoWrapper { Producto = "44724", FiltroProducto = "   " };

            Assert.IsNull(wrapper.AModelo().FiltroProducto);
        }

        [TestMethod]
        public void Wrapper_LlevaLasFechasIdaYVuelta()
        {
            var desde = new DateTime(2026, 9, 1);
            var hasta = new DateTime(2026, 9, 30);
            var wrapper = new OfertaProductoWrapper(new OfertaProductoModel
            {
                Producto = "44724", FechaDesde = desde, FechaHasta = hasta
            });

            Assert.AreEqual(desde, wrapper.AModelo().FechaDesde);
            Assert.AreEqual(hasta, wrapper.AModelo().FechaHasta);
        }

        #region Acumulable con precio especial (Nesto#506, gemela de NestoAPI#589 corte 2)

        [TestMethod]
        public void Modelo_LeeAcumulaPrecioEspecialDelJson()
        {
            var modelo = JsonConvert.DeserializeObject<OfertaProductoModel>(
                "{\"NOrden\":792,\"Producto\":\"44724\",\"AcumulaPrecioEspecial\":true}");

            Assert.IsTrue(modelo.AcumulaPrecioEspecial);
        }

        // Una API anterior no manda el campo: la casilla sale desmarcada, no rompe.
        [TestMethod]
        public void Modelo_SinElCampoEnElJson_EsFalse()
        {
            var modelo = JsonConvert.DeserializeObject<OfertaProductoModel>("{\"NOrden\":792,\"Producto\":\"44724\"}");

            Assert.IsFalse(modelo.AcumulaPrecioEspecial);
        }

        // En el PUT un null sería «no tocar»: el false tiene que viajar explícito para poder apagarla.
        [TestMethod]
        public void Modelo_AlSerializar_MandaSiempreElValor()
        {
            var json = JsonConvert.SerializeObject(new OfertaProductoWrapper { Producto = "44724" }.AModelo());

            StringAssert.Contains(json, "\"AcumulaPrecioEspecial\":false");
        }

        [TestMethod]
        public async Task Cargar_TraeLaCasillaDelServidor()
        {
            A.CallTo(() => _service.GetOfertasProducto(A<bool>._))
                .Returns(Task.FromResult(new List<OfertaProductoModel>
                {
                    new OfertaProductoModel { NOrden = 800, Producto = "45929", CantidadConPrecio = 6, CantidadRegalo = 1,
                                              AcumulaPrecioEspecial = true, Vigente = true }
                }));
            var vm = CrearViewModel();

            vm.CargarCommand.Execute(null);
            await Task.Delay(80);

            OfertaProductoWrapper oferta = vm.OfertasProducto.Single();
            Assert.IsTrue(oferta.AcumulaPrecioEspecial);
            Assert.IsFalse(oferta.HaCambiado);
        }

        [TestMethod]
        public async Task Guardar_Existente_MarcadaConFechaFin_MandaTrueSinPreguntar()
        {
            OfertaProductoModel enviado = null;
            A.CallTo(() => _service.UpdateOfertaProducto(A<int>._, A<OfertaProductoModel>._))
                .Invokes((int _, OfertaProductoModel m) => enviado = m)
                .Returns(Task.FromResult(new OfertaProductoModel { NOrden = 800, Producto = "45929", AcumulaPrecioEspecial = true }));
            var vm = CrearViewModel();
            var oferta = new OfertaProductoWrapper(new OfertaProductoModel
            {
                NOrden = 800, Producto = "45929", CantidadConPrecio = 6, CantidadRegalo = 1, FechaHasta = new DateTime(2026, 12, 16)
            });
            oferta.AcumulaPrecioEspecial = true;

            vm.GuardarOfertaProductoCommand.Execute(oferta);
            await Task.Delay(50);

            Assert.IsTrue(enviado.AcumulaPrecioEspecial);
            Assert.IsTrue(oferta.AcumulaPrecioEspecial);
            A.CallTo(() => _dialogService.ShowConfirmationAnswer(A<string>._, A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Guardar_Existente_Desmarcada_MandaFalseExplicito()
        {
            OfertaProductoModel enviado = null;
            A.CallTo(() => _service.UpdateOfertaProducto(A<int>._, A<OfertaProductoModel>._))
                .Invokes((int _, OfertaProductoModel m) => enviado = m)
                .Returns(Task.FromResult(new OfertaProductoModel { NOrden = 800, Producto = "45929", AcumulaPrecioEspecial = false }));
            var vm = CrearViewModel();
            var oferta = new OfertaProductoWrapper(new OfertaProductoModel
            {
                NOrden = 800, Producto = "45929", CantidadConPrecio = 6, CantidadRegalo = 1, AcumulaPrecioEspecial = true
            });
            oferta.AcumulaPrecioEspecial = false;

            vm.GuardarOfertaProductoCommand.Execute(oferta);
            await Task.Delay(50);

            Assert.IsNotNull(enviado);
            Assert.IsFalse(enviado.AcumulaPrecioEspecial);
            Assert.IsFalse(oferta.AcumulaPrecioEspecial);
        }

        [TestMethod]
        public async Task Guardar_MarcadaSinFechaFin_SiNoConfirma_NoGuarda()
        {
            ResponderALaConfirmacion(ResultadoBoton.Cancel);
            var vm = CrearViewModel();
            var oferta = new OfertaProductoWrapper { Producto = "45929", CantidadConPrecio = 6, CantidadRegalo = 1, AcumulaPrecioEspecial = true };

            vm.GuardarOfertaProductoCommand.Execute(oferta);
            await Task.Delay(50);

            A.CallTo(() => _dialogService.ShowConfirmationAnswer(A<string>._, OfertasCombinadasViewModel.AVISO_ACUMULABLE_SIN_FECHA_FIN))
                .MustHaveHappenedOnceExactly();
            A.CallTo(() => _service.CreateOfertaProducto(A<OfertaProductoModel>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Guardar_MarcadaSinFechaFin_SiConfirma_GuardaTrue()
        {
            ResponderALaConfirmacion(ResultadoBoton.OK);
            OfertaProductoModel enviado = null;
            A.CallTo(() => _service.CreateOfertaProducto(A<OfertaProductoModel>._))
                .Invokes((OfertaProductoModel m) => enviado = m)
                .Returns(Task.FromResult(new OfertaProductoModel { NOrden = 801, Producto = "45929", AcumulaPrecioEspecial = true }));
            var vm = CrearViewModel();
            var oferta = new OfertaProductoWrapper { Producto = "45929", CantidadConPrecio = 6, CantidadRegalo = 1, AcumulaPrecioEspecial = true };

            vm.GuardarOfertaProductoCommand.Execute(oferta);
            await Task.Delay(50);

            Assert.IsTrue(enviado.AcumulaPrecioEspecial);
            Assert.AreEqual(801, oferta.NOrden);
        }

        [TestMethod]
        public void Denegar_DesmarcaYDesactivaLaCasilla()
        {
            var oferta = new OfertaProductoWrapper(new OfertaProductoModel { NOrden = 800, Producto = "45929", AcumulaPrecioEspecial = true });
            Assert.IsTrue(oferta.PuedeAcumularPrecioEspecial);

            oferta.Denegar = true;

            Assert.IsFalse(oferta.AcumulaPrecioEspecial);
            Assert.IsFalse(oferta.PuedeAcumularPrecioEspecial);
            Assert.IsFalse(oferta.AModelo().AcumulaPrecioEspecial);

            oferta.AcumulaPrecioEspecial = true;
            Assert.IsFalse(oferta.AcumulaPrecioEspecial, "Con «Denegar» no se puede volver a marcar");

            oferta.Denegar = false;
            Assert.IsTrue(oferta.PuedeAcumularPrecioEspecial);
            Assert.IsFalse(oferta.AcumulaPrecioEspecial, "Quitar «Denegar» no la vuelve a marcar sola");
        }

        // Si aun así llega el 400 de la API, se enseña tal cual y la fila sigue pendiente de guardar.
        [TestMethod]
        public async Task Guardar_Error400DeLaApi_SeEnsenaTalCual()
        {
            const string mensaje = "Una oferta denegada no puede ser acumulable con precio especial";
            A.CallTo(() => _service.UpdateOfertaProducto(A<int>._, A<OfertaProductoModel>._))
                .ThrowsAsync(new Exception(mensaje));
            var vm = CrearViewModel();
            var oferta = new OfertaProductoWrapper(new OfertaProductoModel
            {
                NOrden = 800, Producto = "45929", CantidadConPrecio = 6, CantidadRegalo = 1, FechaHasta = new DateTime(2026, 12, 16)
            });
            oferta.AcumulaPrecioEspecial = true;

            vm.GuardarOfertaProductoCommand.Execute(oferta);
            await Task.Delay(50);

            A.CallTo(() => _dialogService.ShowError(mensaje)).MustHaveHappenedOnceExactly();
            Assert.IsTrue(oferta.HaCambiado);
        }

        #endregion

        #region Solo Compras y Dirección cambian «Acumulable con precio especial» (NestoAPI#589, 02/12/26)

        private void ConUnaOfertaAcumulableEnElServidor()
        {
            A.CallTo(() => _service.GetOfertasProducto(A<bool>._))
                .Returns(Task.FromResult(new List<OfertaProductoModel>
                {
                    new OfertaProductoModel { NOrden = 800, Producto = "45929", CantidadConPrecio = 6, CantidadRegalo = 1,
                                              AcumulaPrecioEspecial = true, Vigente = true }
                }));
        }

        [TestMethod]
        public async Task Abrir_SinPermiso_LaCasillaSeVePeroDeshabilitadaConSuTooltip()
        {
            ConUnaOfertaAcumulableEnElServidor();
            A.CallTo(() => _service.PuedeMarcarAcumulable()).Returns(Task.FromResult(false));

            var vm = CrearViewModel();
            await Task.Delay(80);

            OfertaProductoWrapper oferta = vm.OfertasProducto.Single();
            Assert.IsFalse(vm.PuedeMarcarAcumulable);
            Assert.IsTrue(oferta.AcumulaPrecioEspecial, "El valor guardado se sigue viendo");
            Assert.IsFalse(oferta.PuedeAcumularPrecioEspecial);
            Assert.AreEqual("Solo Compras o Dirección pueden cambiarla.", oferta.TooltipAcumulable);
        }

        [TestMethod]
        public async Task Abrir_ConPermiso_LaCasillaQuedaHabilitada()
        {
            ConUnaOfertaAcumulableEnElServidor();

            var vm = CrearViewModel();
            await Task.Delay(80);

            OfertaProductoWrapper oferta = vm.OfertasProducto.Single();
            Assert.IsTrue(vm.PuedeMarcarAcumulable);
            Assert.IsTrue(oferta.PuedeAcumularPrecioEspecial);
            Assert.AreEqual(OfertaProductoWrapper.TOOLTIP_ACUMULABLE, oferta.TooltipAcumulable);
        }

        // API vieja (404) o fallo de red: la pantalla sigue como hoy, con la casilla habilitada y sin avisos.
        [TestMethod]
        public async Task Abrir_SiLaConsultaDelPermisoFalla_LaCasillaQuedaHabilitadaSinAvisar()
        {
            ConUnaOfertaAcumulableEnElServidor();
            A.CallTo(() => _service.PuedeMarcarAcumulable()).ThrowsAsync(new Exception("Error: 404"));

            var vm = CrearViewModel();
            await Task.Delay(80);

            Assert.IsTrue(vm.PuedeMarcarAcumulable);
            Assert.IsTrue(vm.OfertasProducto.Single().PuedeAcumularPrecioEspecial);
            A.CallTo(() => _dialogService.ShowError(A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Abrir_SePreguntaElPermisoUnaSolaVez()
        {
            A.CallTo(() => _service.PuedeMarcarAcumulable()).Returns(Task.FromResult(false));
            var vm = CrearViewModel();
            await Task.Delay(80);

            vm.CargarCommand.Execute(null);
            await Task.Delay(80);
            vm.SoloActivas = false;
            await Task.Delay(80);

            A.CallTo(() => _service.PuedeMarcarAcumulable()).MustHaveHappenedOnceExactly();
            Assert.IsTrue(vm.OfertasProducto.All(o => !o.PuedeAcumularPrecioEspecial));
        }

        [TestMethod]
        public async Task NuevaOferta_SinPermiso_SaleConLaCasillaDeshabilitada()
        {
            A.CallTo(() => _service.PuedeMarcarAcumulable()).Returns(Task.FromResult(false));
            var vm = CrearViewModel();
            await Task.Delay(80);

            vm.NuevaOfertaProductoCommand.Execute(null);

            OfertaProductoWrapper nueva = vm.OfertasProducto.Single();
            Assert.IsFalse(nueva.PuedeAcumularPrecioEspecial);
            Assert.IsFalse(nueva.AcumulaPrecioEspecial);
        }

        // Si aun así llega el 403 (p. ej. con la API vieja en el cliente y la nueva en el servidor), su texto tal cual.
        [TestMethod]
        public async Task Guardar_403DeLaApi_SeEnsenaSuTextoTalCualYLaFilaSigueSinGuardar()
        {
            const string mensaje = "Solo Compras o Dirección pueden marcar una oferta como acumulable con el precio especial.";
            A.CallTo(() => _service.UpdateOfertaProducto(A<int>._, A<OfertaProductoModel>._))
                .ThrowsAsync(new Exception(mensaje));
            var vm = CrearViewModel();
            var oferta = new OfertaProductoWrapper(new OfertaProductoModel
            {
                NOrden = 800, Producto = "45929", CantidadConPrecio = 6, CantidadRegalo = 1, FechaHasta = new DateTime(2026, 12, 16)
            });
            oferta.AcumulaPrecioEspecial = true;

            vm.GuardarOfertaProductoCommand.Execute(oferta);
            await Task.Delay(50);

            A.CallTo(() => _dialogService.ShowError(mensaje)).MustHaveHappenedOnceExactly();
            Assert.IsTrue(oferta.HaCambiado);
        }

        [TestMethod]
        public void TextoDel403_TextoPlano_SeQuedaTalCual()
        {
            const string mensaje = "Solo Compras o Dirección pueden marcar una oferta como acumulable con el precio especial.";

            Assert.AreEqual(mensaje, Nesto.Modulos.OfertasCombinadas.Services.OfertasCombinadasService.TextoPlanoDeError(mensaje));
        }

        [TestMethod]
        public void TextoDel403_ComoCadenaJsonOObjetoConMessage_SeQuitanLasComillas()
        {
            const string mensaje = "Solo Compras o Dirección pueden marcar una oferta como acumulable con el precio especial.";

            Assert.AreEqual(mensaje, Nesto.Modulos.OfertasCombinadas.Services.OfertasCombinadasService.TextoPlanoDeError(JsonConvert.SerializeObject(mensaje)));
            Assert.AreEqual(mensaje, Nesto.Modulos.OfertasCombinadas.Services.OfertasCombinadasService.TextoPlanoDeError(
                JsonConvert.SerializeObject(new { Message = mensaje })));
        }

        #endregion
    }
}

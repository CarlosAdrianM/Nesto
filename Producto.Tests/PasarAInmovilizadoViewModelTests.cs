using FakeItEasy;
using Nesto.Infrastructure.Contracts;
using Nesto.Modules.Producto;
using Nesto.Modules.Producto.ViewModels;

namespace Producto.Tests
{
    /// <summary>NestoAPI#913 (30/12/26): pestaña «Pasar a inmovilizado» de la ventana de Alquileres.</summary>
    [TestClass]
    public class PasarAInmovilizadoViewModelTests
    {
        private IServicioAparatos _servicio = null!;
        private IServicioDialogos _dialogos = null!;
        private readonly List<(PeticionAltaInmovilizado Peticion, bool Ensayo)> _llamadas = new();

        [TestInitialize]
        public void Inicializar()
        {
            _servicio = A.Fake<IServicioAparatos>();
            _dialogos = A.Fake<IServicioDialogos>();
            A.CallTo(() => _servicio.LeerCandidatosInmovilizado("40252")).Returns(new CandidatosInmovilizado
            {
                Producto = "40252",
                Nombre = "DEPIBLEND",
                Stock =
                {
                    new StockAltaInmovilizado { Almacen = "ALG", Cantidad = 3, CantidadEmpresa1 = 2, ConUbicaciones = true, Huecos =
                    {
                        new HuecoInmovilizado { Pasillo = "008", Fila = "001", Columna = "001", Cantidad = 1 },
                        new HuecoInmovilizado { Pasillo = "008", Fila = "001", Columna = "002", Cantidad = 1 }
                    } },
                    new StockAltaInmovilizado { Almacen = "ALC", Cantidad = 1, CantidadEmpresa1 = 1 }
                },
                Series = { new SerieCandidata { NumeroSerie = "101266", Registro = 2042, AlmacenEntrada = "ALG" }, new SerieCandidata { NumeroSerie = "99236", AlmacenEntrada = "ALC" } }
            });
            A.CallTo(() => _servicio.LeerGruposInmovilizado(A<int?>._)).ReturnsLazily((int? meses) => Task.FromResult(new GruposAltaInmovilizado
            {
                Grupos = { new GrupoInmovilizado { Numero = "019", Meses = 40 }, new GrupoInmovilizado { Numero = "020", Meses = 24 }, new GrupoInmovilizado { Numero = "021", Meses = 12 } },
                CentroCostePropuesto = "CA",
                GrupoPropuesto = meses == 12 ? "021" : meses == 24 ? "020" : "019",
                CentrosCoste = { new CodigoAltaInmovilizado { Codigo = "DS" }, new CodigoAltaInmovilizado { Codigo = "CA" } },
                Delegaciones = { new CodigoAltaInmovilizado { Codigo = "ALG" }, new CodigoAltaInmovilizado { Codigo = "ALC" } }
            }));
            A.CallTo(() => _servicio.CrearInmovilizado(A<PeticionAltaInmovilizado>._, A<bool>._)).ReturnsLazily((PeticionAltaInmovilizado p, bool ensayo) =>
            {
                _llamadas.Add((p, ensayo));
                return Task.FromResult(new ResultadoAltaInmovilizado { Ensayo = ensayo, SePuedeCrear = true, Descripcion = "DEPIBLEND ref.40252 n/s " + p.NumeroSerie,
                    Registro = p.Registro, Inmovilizado = ensayo ? null : "1829", Codigo = ensayo ? null : "I/1829" });
            });
        }

        private async Task<PasarAInmovilizadoViewModel> Abierto(string serie = "101266", int? cuotas = 12, bool elegirAlmacen = true)
        {
            var vm = new PasarAInmovilizadoViewModel(_servicio, _dialogos);
            await vm.AbrirAsync(" 40252 ", serie, cuotas);
            if (elegirAlmacen)
            {
                vm.Almacen = vm.Almacenes[0];
            }
            return vm;
        }

        private void Contesta(bool si) => A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._, true)).Returns(si);

        [TestMethod]
        public async Task Abrir_ConLaFilaElegida_TraeSerieYGrupoDeSusMeses_YElAlmacenSeElige()
        {
            PasarAInmovilizadoViewModel vm = await Abierto(elegirAlmacen: false);

            Assert.AreEqual("101266", vm.NumeroSerie);
            Assert.IsNull(vm.Almacen, "Hay dos: no se da por hecho Algete");
            Assert.AreEqual("021", vm.Grupo.Numero);
            Assert.AreEqual("CA", vm.CentroCoste.Codigo);
            vm.Almacen = vm.Almacenes[0];
            Assert.AreEqual("ALG", vm.Delegacion.Codigo);
            Assert.IsNull(vm.Hueco, "Hay dos: lo elige la persona");
            Assert.IsFalse(vm.CrearCommand.CanExecute(null));
        }

        [TestMethod]
        public async Task Abrir_SiLaSerieDelRegistroNoSePuedeElegir_NoSeDaPorBuena()
        {
            PasarAInmovilizadoViewModel vm = await Abierto("OTRA");
            Assert.IsNull(vm.Serie);
            Assert.IsNull(vm.NumeroSerie);
            Assert.IsFalse(vm.VerCommand.CanExecute(null));
        }

        [TestMethod]
        public async Task CambiarLosMeses_ProponeOtroGrupo_YSePuedeCambiar()
        {
            PasarAInmovilizadoViewModel vm = await Abierto();
            vm.Duracion = vm.Duraciones[2];
            Assert.AreEqual("020", vm.Grupo.Numero);
            vm.Grupo = vm.Grupos[0];
            Assert.AreEqual("019", vm.Peticion().Grupo);
            Assert.AreEqual(24, vm.Peticion().Meses);
        }

        [TestMethod]
        public async Task ElegirOtraSerie_DiceDondeEntro_PeroNoEligeElAlmacen()
        {
            PasarAInmovilizadoViewModel vm = await Abierto(elegirAlmacen: false);
            vm.Serie = vm.Series[1];
            Assert.AreEqual("99236", vm.NumeroSerie);
            Assert.IsNull(vm.Almacen);
            StringAssert.Contains(vm.PistaAlmacen, "ALC");
            Assert.IsNull(vm.Peticion().Registro);
        }

        [TestMethod]
        public async Task Ver_SinAlmacen_LoPideYNoLlama()
        {
            PasarAInmovilizadoViewModel vm = await Abierto(elegirAlmacen: false);
            Assert.IsTrue(vm.VerCommand.CanExecute(null));
            await vm.VerCommand.ExecuteAsync(null);
            StringAssert.Contains(vm.Mensaje, "almacén");
            Assert.AreEqual(0, _llamadas.Count);
        }

        [TestMethod]
        public async Task DelegacionYCentro_SeProponenYSePuedenCambiar()
        {
            PasarAInmovilizadoViewModel vm = await Abierto();
            vm.Almacen = vm.Almacenes[1];
            Assert.AreEqual("ALC|CA", $"{vm.Peticion().Delegacion}|{vm.Peticion().CentroCoste}");
            vm.Delegacion = vm.Delegaciones[0];
            vm.CentroCoste = vm.CentrosCoste[0];
            Assert.AreEqual("ALC|ALG|DS", $"{vm.Peticion().Almacen}|{vm.Peticion().Delegacion}|{vm.Peticion().CentroCoste}");
            await vm.BuscarCommand.ExecuteAsync(null);
            Assert.AreEqual("CA", vm.CentroCoste.Codigo, "El cambio era para el otro aparato");
        }

        [TestMethod]
        public async Task EnUnaTiendaSinRegistroNiCliente_ConUnSoloAlmacen_YaElegido()
        {
            A.CallTo(() => _servicio.LeerCandidatosInmovilizado("40252")).Returns(new CandidatosInmovilizado
            {
                Producto = "40252",
                Stock = { new StockAltaInmovilizado { Almacen = "ALG", Cantidad = -1 }, new StockAltaInmovilizado { Almacen = "ALC", Cantidad = 1, CantidadEmpresa1 = 1 } },
                Series = { new SerieCandidata { NumeroSerie = "EXPO-1", AlmacenEntrada = "ALC" } }
            });
            PasarAInmovilizadoViewModel vm = await Abierto(null, null, elegirAlmacen: false);
            Assert.AreEqual("ALC", vm.Almacen.Almacen);
            Assert.IsNull(vm.PistaAlmacen);
            vm.Serie = vm.Series[0];
            await vm.VerCommand.ExecuteAsync(null);
            Assert.IsTrue(vm.HayPrevio);
            Assert.AreEqual("019|ALC|CA", $"{_llamadas[0].Peticion.Grupo}|{_llamadas[0].Peticion.Delegacion}|{_llamadas[0].Peticion.CentroCoste}");
            Assert.IsNull(_llamadas[0].Peticion.Registro);
        }

        [TestMethod]
        public void Grupo_EnsenaSusMeses()
            => Assert.AreEqual("019 Herramientas y útiles · 40 meses", new GrupoInmovilizado { Numero = "019", Descripcion = "Herramientas y útiles ", Meses = 40 }.Texto);

        [TestMethod]
        public async Task Ver_YCrear_ConConfirmacion_AvisaALaVentana()
        {
            Contesta(true);
            PasarAInmovilizadoViewModel vm = await Abierto();
            (int?, string) avisado = default;
            vm.AlCrear = (registro, numero) => avisado = (registro, numero);
            vm.CentroCoste = vm.CentrosCoste[0];
            vm.Hueco = vm.Huecos[1];

            await vm.VerCommand.ExecuteAsync(null);
            Assert.IsTrue(vm.CrearCommand.CanExecute(null));
            await vm.CrearCommand.ExecuteAsync(null);

            CollectionAssert.AreEqual(new[] { true, false }, _llamadas.Select(l => l.Ensayo).ToList());
            Assert.AreEqual("002", _llamadas[1].Peticion.Columna);
            Assert.AreEqual((2042, "1829"), avisado);
            StringAssert.Contains(vm.Mensaje, "I/1829");
            Assert.IsNull(vm.Previo);
        }

        [TestMethod]
        public async Task Crear_SiDiceQueNo_NoCrea()
        {
            Contesta(false);
            PasarAInmovilizadoViewModel vm = await Abierto();
            vm.CentroCoste = vm.CentrosCoste[0];
            await vm.VerCommand.ExecuteAsync(null);
            await vm.CrearCommand.ExecuteAsync(null);
            Assert.IsTrue(_llamadas.All(l => l.Ensayo));
        }

        [TestMethod]
        public async Task CambiarAlgoDespuesDeVerlo_ObligaAVolverAVerlo()
        {
            PasarAInmovilizadoViewModel vm = await Abierto();
            vm.CentroCoste = vm.CentrosCoste[0];
            await vm.VerCommand.ExecuteAsync(null);
            vm.Grupo = vm.Grupos[0];
            Assert.IsFalse(vm.HayPrevio);
            Assert.IsFalse(vm.CrearCommand.CanExecute(null));
        }

        [TestMethod]
        public async Task SerieQueNoConsta_SoloConfirmando_YCambiarlaVuelveAPreguntar()
        {
            A.CallTo(() => _servicio.CrearInmovilizado(A<PeticionAltaInmovilizado>.That.Matches(p => !p.ConfirmarSerieNoConocida), A<bool>._))
                .ThrowsAsync(new AparatosApiException("La serie X-1 no consta.", System.Net.HttpStatusCode.Conflict, "SERIE_NO_CONOCIDA"));
            PasarAInmovilizadoViewModel vm = await Abierto(null);
            vm.CentroCoste = vm.CentrosCoste[0];
            vm.NumeroSerie = "X-1";

            Contesta(false);
            await vm.VerCommand.ExecuteAsync(null);
            Assert.IsFalse(vm.HayPrevio);
            Assert.AreEqual("La serie X-1 no consta.", vm.Mensaje);

            Contesta(true);
            await vm.VerCommand.ExecuteAsync(null);
            Assert.IsTrue(vm.HayPrevio);
            Assert.IsTrue(vm.Peticion().ConfirmarSerieNoConocida);
            vm.NumeroSerie = "X-2";
            Assert.IsFalse(vm.Peticion().ConfirmarSerieNoConocida);
        }

        [TestMethod]
        public async Task Crear_SinRespuesta_NoDiceQueNoSeHaHecho()
        {
            Contesta(true);
            PasarAInmovilizadoViewModel vm = await Abierto();
            vm.CentroCoste = vm.CentrosCoste[0];
            await vm.VerCommand.ExecuteAsync(null);
            A.CallTo(() => _servicio.CrearInmovilizado(A<PeticionAltaInmovilizado>._, false)).ThrowsAsync(new TaskCanceledException("Tiempo agotado."));
            await vm.CrearCommand.ExecuteAsync(null);
            StringAssert.StartsWith(vm.Mensaje, "No se sabe si se ha creado");
            Assert.IsFalse(vm.EstaOcupado);
        }

        [TestMethod]
        public async Task Permiso_SiLaApiFalla_No()
        {
            A.CallTo(() => _servicio.PuedeCrearInmovilizado()).ThrowsAsync(new AparatosApiException("404"));
            Assert.IsFalse(await new PasarAInmovilizadoViewModel(_servicio, _dialogos).ComprobarPermisoAsync());
        }

        [TestMethod]
        public void Vista_SeCreaYEnlazaConDatosSinErrores()
        {
            Exception? error = null;
            var hilo = new Thread(() =>
            {
                try
                {
                    var vm = new PasarAInmovilizadoViewModel(_servicio, _dialogos);
                    vm.AbrirAsync("40252", "101266", 12).GetAwaiter().GetResult(); // los fakes contestan en el acto
                    vm.Almacen = vm.Almacenes[0];
                    vm.VerCommand.ExecuteAsync(null).GetAwaiter().GetResult();
                    var vista = new Nesto.Modules.Producto.Views.PasarAInmovilizadoView { DataContext = vm };
                    var ventana = new System.Windows.Window { Content = vista, Width = 1300, Height = 420, ShowInTaskbar = false, WindowStyle = System.Windows.WindowStyle.None, Left = -10000, Top = -10000 };
                    ventana.Show();
                    System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                    Assert.AreEqual("021", ((GrupoInmovilizado)((System.Windows.Controls.ComboBox)vista.FindName("cmbGrupo")).SelectedItem).Numero);
                    Assert.AreEqual("ALG", ((CodigoAltaInmovilizado)((System.Windows.Controls.ComboBox)vista.FindName("cmbDelegacion")).SelectedItem).Codigo);
                    Assert.AreEqual("CA", ((CodigoAltaInmovilizado)((System.Windows.Controls.ComboBox)vista.FindName("cmbCentro")).SelectedItem).Codigo);
                    Assert.AreEqual("101266", ((System.Windows.Controls.TextBox)vista.FindName("txtSerie")).Text);
                    Assert.IsTrue(vm.HayPrevio, "Pintar la vista no cambia nada de lo elegido");
                    ventana.Close();
                }
                catch (Exception ex)
                {
                    error = ex;
                }
                finally
                {
                    System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown();
                }
            });
            hilo.SetApartmentState(ApartmentState.STA);
            hilo.Start();
            hilo.Join();
            Assert.IsNull(error, error?.ToString());
        }

        [TestMethod]
        public void Servicio_UrlsYErrorConSuCodigo()
        {
            Assert.AreEqual("Aparatos/Inmovilizados/Crear?ensayo=true", ServicioAparatos.UrlCrear(true));
            Assert.AreEqual("Aparatos/Inmovilizados/Grupos?meses=12", ServicioAparatos.UrlGrupos(12));
            Assert.AreEqual("Aparatos/Inmovilizados/Candidatos?producto=40252", ServicioAparatos.UrlCandidatos(" 40252 "));
            var (mensaje, codigo) = ServicioAparatos.LeerError("{\"error\":{\"code\":\"SIN_STOCK\",\"message\":\"No hay stock.\"}}");
            Assert.AreEqual("No hay stock.", mensaje);
            Assert.AreEqual("SIN_STOCK", codigo);
        }
    }
}

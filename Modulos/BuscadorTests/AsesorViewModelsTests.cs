using ControlesUsuario.Models;
using ControlesUsuario.Services;
using FakeItEasy;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Menu;
using Nesto.Modulos.Buscador.Models;
using Nesto.Modulos.Buscador.Services;
using Nesto.Modulos.Buscador.ViewModels;
using System.Windows.Input;

namespace Nesto.Modulos.Buscador.Tests
{
    /// <summary>
    /// Buscador asesor (Carlos 18/12/26): la barra de la pantalla principal, la pestaña «Asesor» y el juego dentro de la
    /// conversación (cada gesto se guarda solo; un fallo se marca «sin guardar» y se reintenta con el siguiente gesto).
    /// </summary>
    [TestClass]
    public class AsesorViewModelsTests
    {
        internal sealed class Comando : ICommand
        {
            public bool Puede { get; set; } = true;
            public int Ejecuciones { get; private set; }
            public event EventHandler CanExecuteChanged { add { } remove { } }
            public bool CanExecute(object parameter) => Puede;
            public void Execute(object parameter) => Ejecuciones++;
        }

        internal static RespuestaAsesorModel RespuestaConTres(int mensaje = 128) => new RespuestaAsesorModel
        {
            Charla = Guid.Parse("3f2a0000-0000-0000-0000-000000000000"),
            Mensaje = mensaje,
            Tipo = "recomendar",
            PreguntaClave = "¿La quiere para el día o para la noche?",
            SegunRespuesta = new List<SegunRespuestaAsesorModel>
            {
                new SegunRespuestaAsesorModel { Si = "Para el día", Producto = "40123" },
                new SegunRespuestaAsesorModel { Si = "Para la noche", Producto = "40124" }
            },
            Opciones = new List<ProductoAsesorModel>
            {
                new ProductoAsesorModel { Producto = "40123", Nombre = "Crema A", PorQue = "Muy nutritiva", Disponible = 12, Precio = 24.9m },
                new ProductoAsesorModel { Producto = "40124", Nombre = "Crema B", PorQue = "Sin perfume", Disponible = 0 },
                new ProductoAsesorModel { Producto = "40125", Nombre = "Crema C", PorQue = "Barata" }
            },
            Puntos = new PuntosPreguntaModel { Ganados = 1, Total = 37 }
        };

        private static (TurnoAsesorViewModel, IServicioAsesor, EstadoAsesor) TurnoConJuego()
        {
            IServicioAsesor servicio = A.Fake<IServicioAsesor>();
            var estado = new EstadoAsesor(servicio);
            estado.ActualizarTotal(30);
            var turno = new TurnoAsesorViewModel("crema para piel seca", servicio, estado, _ => { }, _ => Task.CompletedTask);
            turno.PonerRespuesta(RespuestaConTres());
            return (turno, servicio, estado);
        }

        #region Pantalla principal

        private static (InicioAsesorViewModel, IServicioNavegacion, Comando, IServicioBusquedaAutocomplete, IServicioAsesor) Inicio(
            Func<int, CancellationToken, Task> esperar = null)
        {
            IServicioAsesor servicio = A.Fake<IServicioAsesor>();
            IServicioNavegacion navegacion = A.Fake<IServicioNavegacion>();
            var comando = new Comando();
            var clientes = new ElementoMenu(MapaMenuPorRol.Clave("Clientes", "Ventas", "Pedidos")) { Titulo = "Pedidos", Comando = comando };
            CatalogoMenu catalogo = CatalogoMenu.Construir(new ElementoMenuBase[] { clientes }, null);
            IServicioBusquedaAutocomplete productos = A.Fake<IServicioBusquedaAutocomplete>();
            A.CallTo(() => productos.BuscarSugerenciasAsync(A<string>._, A<string>._, A<int>._, A<CancellationToken>._))
                .Returns(Task.FromResult<IList<AutocompleteItem>>(new List<AutocompleteItem>
                {
                    new AutocompleteItem { Id = "40123", Texto = "Crema pedicura", TextoSecundario = "Marca", Tamanno = 250, UnidadMedida = "ml" }
                }));
            var vm = new InicioAsesorViewModel(servicio, new EstadoAsesor(servicio), navegacion, () => catalogo, productos, null,
                esperar ?? ((ms, ct) => Task.CompletedTask));
            return (vm, navegacion, comando, productos, servicio);
        }

        [TestMethod]
        public void Barra_PrimeroPreguntarLuegoPantallasYProductos()
        {
            (InicioAsesorViewModel vm, _, _, _, _) = Inicio();

            vm.Texto = "pedi";

            Assert.AreEqual(TipoSugerenciaInicio.Preguntar, vm.Sugerencias[0].Tipo);
            Assert.AreEqual("Preguntar al asesor: «pedi»", vm.Sugerencias[0].Texto);
            // Carlos 23/12/26: una sola palabra que es el principio de una pantalla elige la pantalla, no la pregunta
            Assert.AreEqual("Pedidos de venta", vm.Seleccionada.Texto);
            CollectionAssert.AreEqual(new[] { "Pantallas", "Pedidos de venta", "Productos", "Crema pedicura" },
                vm.Sugerencias.Skip(1).Select(s => s.Texto).ToArray());
            Assert.AreEqual("Ref. 40123 · 250 ml · Marca", vm.Sugerencias.Last().Detalle);
        }

        [TestMethod]
        public void Barra_UnaLetra_SoloPreguntar_YVacioNada()
        {
            (InicioAsesorViewModel vm, _, _, IServicioBusquedaAutocomplete productos, _) = Inicio();
            vm.Texto = "p";
            Assert.AreEqual(1, vm.Sugerencias.Count);
            vm.Texto = "";
            Assert.IsFalse(vm.HaySugerencias);
            A.CallTo(() => productos.BuscarSugerenciasAsync(A<string>._, A<string>._, A<int>._, A<CancellationToken>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public void Barra_IntroSinElegir_PreguntaAlAsesor()
        {
            (InicioAsesorViewModel vm, IServicioNavegacion navegacion, _, _, _) = Inicio();
            vm.Texto = "crema para piel muy seca";

            Assert.IsTrue(vm.Ejecutar());

            A.CallTo(() => navegacion.RequestNavigate("MainRegion", "AsesorView",
                A<ParametrosNavegacion>.That.Matches(p => p.GetValue<string>("preguntaAsesor") == "crema para piel muy seca"))).MustHaveHappenedOnceExactly();
            Assert.AreEqual(string.Empty, vm.Texto, "La barra se queda limpia");
        }

        [TestMethod]
        public void Barra_FlechasSaltanTitulos_EIntroAbreLaPantallaConSuComando()
        {
            (InicioAsesorViewModel vm, IServicioNavegacion navegacion, Comando comando, _, _) = Inicio();
            vm.Texto = "venta";
            Assert.AreEqual(TipoSugerenciaInicio.Preguntar, vm.Seleccionada.Tipo, "No es el principio del título: sigue elegida la pregunta");

            vm.Mover(+1);
            Assert.AreEqual("Pedidos de venta", vm.Seleccionada.Texto, "Salta el título «Pantallas»");
            Assert.IsTrue(vm.Ejecutar());
            Assert.AreEqual(1, comando.Ejecuciones);
            A.CallTo(() => navegacion.RequestNavigate(A<string>._, A<string>._, A<ParametrosNavegacion>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public void Barra_UnaPalabraQueEmpiezaUnaPantalla_IntroAbreLaPantallaYNoPregunta()
        {
            // Carlos 23/12/26: Ctrl+K, «ban», Intro le preguntaba «ban» al asesor (y daba un punto) en vez de abrir Bancos
            (InicioAsesorViewModel vm, IServicioNavegacion navegacion, Comando comando, _, _) = Inicio();
            vm.Texto = "pedi";

            Assert.AreEqual(TipoSugerenciaInicio.Pantalla, vm.Seleccionada.Tipo);
            Assert.AreEqual(1, vm.Sugerencias.Count(s => s.Seleccionada), "Una sola fila marcada");
            Assert.IsTrue(vm.Ejecutar());

            Assert.AreEqual(1, comando.Ejecuciones);
            A.CallTo(() => navegacion.RequestNavigate(A<string>._, A<string>._, A<ParametrosNavegacion>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public void Barra_VariasPalabrasOUnaPregunta_SigueElegidaLaPregunta()
        {
            (InicioAsesorViewModel vm, _, _, _, _) = Inicio();

            vm.Texto = "pedidos de";
            Assert.AreEqual(TipoSugerenciaInicio.Preguntar, vm.Seleccionada.Tipo);
            vm.Texto = "¿pedidos?";
            Assert.AreEqual(TipoSugerenciaInicio.Preguntar, vm.Seleccionada.Tipo);

            Assert.IsTrue(ReglasPantallaAsesor.EligeLaPantalla(" ban ", true));
            Assert.IsFalse(ReglasPantallaAsesor.EligeLaPantalla("ban", false), "No es el principio de ningún título");
            Assert.IsFalse(ReglasPantallaAsesor.EligeLaPantalla("b", true), "Con una letra no hay sugerencias");
        }

        [TestMethod]
        public void Barra_ElegirProducto_AbreSuFicha()
        {
            (InicioAsesorViewModel vm, IServicioNavegacion navegacion, _, _, _) = Inicio();
            vm.Texto = "venta";
            vm.Mover(-1);
            Assert.AreEqual(TipoSugerenciaInicio.Producto, vm.Seleccionada.Tipo, "Arriba desde la primera da la vuelta");

            Assert.IsTrue(vm.Ejecutar());

            A.CallTo(() => navegacion.RequestNavigate("MainRegion", "ProductoView",
                A<ParametrosNavegacion>.That.Matches(p => p.GetValue<string>("numeroProductoParameter") == "40123"))).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void Barra_SiSeSigueEscribiendo_NoSePidenLosProductosViejos()
        {
            var esperas = new List<TaskCompletionSource<bool>>();
            (InicioAsesorViewModel vm, _, _, IServicioBusquedaAutocomplete productos, _) = Inicio((ms, ct) =>
            {
                var tcs = new TaskCompletionSource<bool>();
                ct.Register(() => tcs.TrySetCanceled());
                esperas.Add(tcs);
                return tcs.Task;
            });
            vm.Texto = "cr";
            vm.Texto = "cre";
            esperas[1].SetResult(true);

            A.CallTo(() => productos.BuscarSugerenciasAsync("cr", A<string>._, A<int>._, A<CancellationToken>._)).MustNotHaveHappened();
            A.CallTo(() => productos.BuscarSugerenciasAsync("cre", A<string>._, A<int>._, A<CancellationToken>._)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void Barra_Esc_Borra()
        {
            (InicioAsesorViewModel vm, _, _, _, _) = Inicio();
            vm.Texto = "algo";
            vm.Cancelar();
            Assert.AreEqual(string.Empty, vm.Texto);
            Assert.IsFalse(vm.HaySugerencias);
        }

        [TestMethod]
        public async Task Inicio_RetoYMarcador_ConElJuego()
        {
            (InicioAsesorViewModel vm, IServicioNavegacion navegacion, _, _, IServicioAsesor servicio) = Inicio();
            A.CallTo(() => servicio.Marcador()).Returns(new MarcadorAsesorModel { Yo = new YoMarcadorModel { Puntos = 34, PuestoSemana = 3 } });
            A.CallTo(() => servicio.Reto(false)).Returns(new RetoAsesorModel { Mensaje = 97, Pregunta = "¿Qué crema recomendaría?", ValoradoPor = 2, PuntosPosibles = 9 });

            await vm.CargarJuegoAsync();

            Assert.IsTrue(vm.HayMarcador);
            Assert.AreEqual("34 puntos · 3.º esta semana", vm.TextoMarcador);
            Assert.IsTrue(vm.HayReto);
            Assert.AreEqual("Hasta 9 puntos · Lo han valorado 2 compañeros", vm.DetalleReto);
            vm.AbrirRetoCommand.Execute(null);
            A.CallTo(() => navegacion.RequestNavigate("MainRegion", "AsesorView",
                A<ParametrosNavegacion>.That.Matches(p => p.GetValue<string>("modoAsesor") == "reto"))).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task Inicio_SinTablasDelJuego_NoSeEnsenaNada()
        {
            (InicioAsesorViewModel vm, _, _, _, IServicioAsesor servicio) = Inicio();
            A.CallTo(() => servicio.Marcador()).ThrowsAsync(new AsesorApiException(503, AsesorApiException.CODIGO_JUEGO_SIN_TABLAS, "x"));

            await vm.CargarJuegoAsync();

            Assert.IsFalse(vm.HayMarcador);
            Assert.IsFalse(vm.HayReto);
            A.CallTo(() => servicio.Reto(A<bool>._)).MustNotHaveHappened();
        }

        #endregion

        #region Turno y juego

        [TestMethod]
        public void Turno_RespuestaDeRecomendar()
        {
            (TurnoAsesorViewModel turno, _, _) = TurnoConJuego();

            Assert.IsTrue(turno.EsRecomendar);
            Assert.AreEqual(3, turno.Tarjetas.Count);
            Assert.AreEqual("12 disponibles", turno.Tarjetas[0].Disponible);
            Assert.IsTrue(turno.Tarjetas[1].SinStock);
            Assert.AreEqual("24,90 €", turno.Tarjetas[0].Precio);
            CollectionAssert.AreEqual(new[] { "Para el día", "Para la noche" }, turno.RespuestasPosibles.Select(r => r.Texto).ToArray());
            Assert.IsTrue(turno.JuegoVisible);
            Assert.IsFalse(turno.Esperando);
        }

        [TestMethod]
        public void Turno_Duda_ConNoLoSabemos()
        {
            IServicioAsesor servicio = A.Fake<IServicioAsesor>();
            var estado = new EstadoAsesor(servicio);
            estado.ActualizarTotal(1);
            var turno = new TurnoAsesorViewModel("¿se puede mezclar?", servicio, estado, _ => { }, _ => Task.CompletedTask);
            turno.PonerRespuesta(new RespuestaAsesorModel
            {
                Mensaje = 5, Tipo = "duda", Respuesta = "No conviene.", Sabe = "parte",
                Nombrados = new List<ProductoAsesorModel> { new ProductoAsesorModel { Producto = "1", Nombre = "Uno" } }
            });

            Assert.IsTrue(turno.HayTextoRespuesta);
            Assert.IsTrue(turno.NoLoSabemos);
            Assert.IsTrue(turno.HayNombrados);
            Assert.IsFalse(turno.JuegoVisible, "Las dudas no llevan el juego de las opciones");
        }

        [TestMethod]
        public async Task Juego_CadaGestoGuardaLaValoracionCompleta_YAnimaLosPuntos()
        {
            (TurnoAsesorViewModel turno, IServicioAsesor servicio, EstadoAsesor estado) = TurnoConJuego();
            var valoraciones = new List<ValoracionAsesorModel>();
            A.CallTo(() => servicio.Valorar(128, A<ValoracionAsesorModel>._))
                .Invokes((int _, ValoracionAsesorModel v) => valoraciones.Add(v))
                .ReturnsLazily(() => new RespuestaValoracionModel
                {
                    Mensaje = 128,
                    Puntos = new PuntosValoracionModel { Ganados = 2, Antes = 0, Total = 32, Desglose = new List<DesglosePuntosModel> { new DesglosePuntosModel { Concepto = "Juzgar", Texto = "Juzgar una opción", Puntos = 2 } } }
                });

            turno.Tarjetas[1].NoEncajaCommand.Execute(null);
            await Task.Yield();

            Assert.AreEqual(1, valoraciones.Count);
            Assert.AreEqual(JuicioOpcionModel.NO_ENCAJA, valoraciones[0].Opciones.Single().Juicio);
            Assert.AreEqual("+2", turno.Tarjetas[1].PuntosAnimados, "El «+2» junto al gesto");
            Assert.AreEqual(32, estado.Total, "El contador de la cabecera");
            Assert.AreEqual("2 puntos por esta respuesta", turno.TextoPuntos);

            turno.Tarjetas[1].Motivo = "Lleva perfume y es para piel sensible";
            turno.MoverTarjeta(turno.Tarjetas[2], -2);

            Assert.AreEqual(3, valoraciones.Count);
            Assert.AreEqual("Lleva perfume y es para piel sensible", valoraciones[1].Opciones.Single().Motivo);
            CollectionAssert.AreEqual(new[] { "40125", "40123", "40124" }, valoraciones[2].ProductosOrden);
        }

        [TestMethod]
        public void Juego_ElMismoJuicioOtraVez_LoQuita()
        {
            (TurnoAsesorViewModel turno, IServicioAsesor servicio, _) = TurnoConJuego();
            turno.Tarjetas[0].RecomendariaCommand.Execute(null);
            Assert.IsTrue(turno.Tarjetas[0].Recomendaria);
            turno.Tarjetas[0].RecomendariaCommand.Execute(null);
            Assert.IsFalse(turno.Tarjetas[0].Recomendaria);
            Assert.IsNull(turno.ConstruirValoracion().Opciones);
        }

        [TestMethod]
        public async Task Juego_FalloAlGuardar_SinGuardarYSeReintentaConElSiguienteGesto()
        {
            (TurnoAsesorViewModel turno, IServicioAsesor servicio, _) = TurnoConJuego();
            A.CallTo(() => servicio.Valorar(A<int>._, A<ValoracionAsesorModel>._))
                .Throws(new AsesorApiException(0, null, null)).Once()
                .Then.Returns(new RespuestaValoracionModel { Mensaje = 128 });

            turno.Tarjetas[0].RecomendariaCommand.Execute(null);
            await Task.Yield();
            Assert.IsTrue(turno.SinGuardar);
            Assert.AreEqual(ReglasPantallaAsesor.TEXTO_SIN_GUARDAR, turno.EstadoGuardado);

            turno.FaltaPreguntar = "Si tiene la piel sensible";
            await Task.Yield();
            Assert.IsFalse(turno.SinGuardar);
            A.CallTo(() => servicio.Valorar(128, A<ValoracionAsesorModel>.That.Matches(v =>
                v.Opciones.Count == 1 && v.FaltaPreguntar == "Si tiene la piel sensible"))).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task Juego_GestosMientrasSeGuarda_SeMandaLaUltimaAlTerminar()
        {
            (TurnoAsesorViewModel turno, IServicioAsesor servicio, _) = TurnoConJuego();
            var primera = new TaskCompletionSource<RespuestaValoracionModel>();
            var mandadas = new List<ValoracionAsesorModel>();
            A.CallTo(() => servicio.Valorar(A<int>._, A<ValoracionAsesorModel>._))
                .Invokes((int _, ValoracionAsesorModel v) => mandadas.Add(v))
                .ReturnsNextFromSequence(primera.Task, Task.FromResult(new RespuestaValoracionModel()));

            turno.Tarjetas[0].RecomendariaCommand.Execute(null);
            turno.Tarjetas[1].NoEncajaCommand.Execute(null);
            turno.Tarjetas[2].NoEncajaCommand.Execute(null);
            Assert.AreEqual(1, mandadas.Count, "Una a la vez");
            primera.SetResult(new RespuestaValoracionModel());
            await Task.Yield();

            Assert.AreEqual(2, mandadas.Count, "Los dos gestos de después van juntos en una");
            Assert.AreEqual(3, mandadas[1].Opciones.Count);
        }

        [TestMethod]
        public void Juego_EchaEnFalta_SinRepetidosNiOpciones()
        {
            (TurnoAsesorViewModel turno, IServicioAsesor servicio, _) = TurnoConJuego();
            A.CallTo(() => servicio.Valorar(A<int>._, A<ValoracionAsesorModel>._)).Returns(new RespuestaValoracionModel());
            turno.AnadirEnFalta("39001", "Crema atópica");
            turno.AnadirEnFalta(" 39001 ", "Crema atópica");
            turno.AnadirEnFalta("40123", "Ya es una opción");
            Assert.AreEqual(1, turno.EchadosEnFalta.Count);

            turno.EchadosEnFalta[0].Motivo = "Es la que mejor va a pieles atópicas";
            ValoracionAsesorModel v = turno.ConstruirValoracion();
            CollectionAssert.AreEqual(new[] { "39001" }, v.ProductosEchaEnFalta);
            Assert.AreEqual("Es la que mejor va a pieles atópicas", v.MotivosEchaEnFalta["39001"]);

            turno.EchadosEnFalta[0].QuitarCommand.Execute(null);
            Assert.AreEqual(0, turno.EchadosEnFalta.Count);
            A.CallTo(() => servicio.Valorar(128, A<ValoracionAsesorModel>.That.Matches(x => x.ProductosEchaEnFalta == null)))
                .MustHaveHappened();
        }

        [TestMethod]
        public void Juego_SinJuegoDisponible_NoSeGuardaNiSeEnsena()
        {
            (TurnoAsesorViewModel turno, IServicioAsesor servicio, EstadoAsesor estado) = TurnoConJuego();
            estado.JuegoNoDisponible();
            turno.ActualizarJuego();
            Assert.IsFalse(turno.JuegoVisible);
            turno.Tarjetas[0].RecomendariaCommand.Execute(null);
            A.CallTo(() => servicio.Valorar(A<int>._, A<ValoracionAsesorModel>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public void Juego_RestaurarUnaCharlaGuardada_SinVolverAGuardar()
        {
            (TurnoAsesorViewModel turno, IServicioAsesor servicio, _) = TurnoConJuego();
            turno.Restaurar(new ValoracionAsesorModel
            {
                ProductosOrden = new List<string> { "40125", "40123", "40124" },
                Opciones = new List<JuicioOpcionModel> { new JuicioOpcionModel { Producto = "40124", Juicio = "NoEncaja", Motivo = "Perfume" } },
                ProductosEchaEnFalta = new List<string> { "39001" },
                FaltaPreguntar = "Edad",
                Dano = true,
                Comentario = "Embarazo"
            });

            CollectionAssert.AreEqual(new[] { "40125", "40123", "40124" }, turno.Tarjetas.Select(t => t.Producto).ToArray());
            Assert.IsTrue(turno.Tarjetas[2].NoEncaja);
            Assert.AreEqual("Perfume", turno.Tarjetas[2].Motivo);
            Assert.AreEqual(1, turno.EchadosEnFalta.Count);
            Assert.IsTrue(turno.Dano);
            Assert.AreEqual("Embarazo", turno.MotivoDano);
            A.CallTo(() => servicio.Valorar(A<int>._, A<ValoracionAsesorModel>._)).MustNotHaveHappened();
            CollectionAssert.AreEqual(new[] { "40125", "40123", "40124" }, turno.ConstruirValoracion().ProductosOrden,
                "El orden se compara con el que propuso el asesor");
        }

        #endregion

        #region Pestaña

        private static (AsesorViewModel, IServicioAsesor, IServicioNavegacion, EstadoAsesor) Pestana()
        {
            IServicioAsesor servicio = A.Fake<IServicioAsesor>();
            IServicioNavegacion navegacion = A.Fake<IServicioNavegacion>();
            var estado = new EstadoAsesor(servicio);
            var vm = new AsesorViewModel(servicio, estado, navegacion, new SinPasosAsesorEnVivo(), (Action<Exception, string>)null, accion => accion());
            return (vm, servicio, navegacion, estado);
        }

        [TestMethod]
        public async Task Pestana_PreguntaYSigueLaCharla()
        {
            (AsesorViewModel vm, IServicioAsesor servicio, _, EstadoAsesor estado) = Pestana();
            A.CallTo(() => servicio.Preguntar(A<PreguntaAsesorModel>._, A<CancellationToken>._)).Returns(RespuestaConTres());

            await vm.PreguntarAsync("crema para piel seca");
            await vm.PreguntarAsync("Para el día");

            A.CallTo(() => servicio.Preguntar(A<PreguntaAsesorModel>.That.Matches(p => p.Charla == null && !string.IsNullOrEmpty(p.IdPeticion)), A<CancellationToken>._))
                .MustHaveHappenedOnceExactly();
            A.CallTo(() => servicio.Preguntar(A<PreguntaAsesorModel>.That.Matches(p => p.Charla == Guid.Parse("3f2a0000-0000-0000-0000-000000000000")), A<CancellationToken>._))
                .MustHaveHappenedOnceExactly();
            Assert.AreEqual(2, vm.Turnos.Count);
            Assert.AreEqual(37, estado.Total);
            Assert.AreEqual("+1", vm.Turnos[0].PuntosAnimados);
            Assert.IsFalse(vm.Esperando);
        }

        [TestMethod]
        public async Task Pestana_BotonDeLaPreguntaClave_EsUnaContinuacion()
        {
            (AsesorViewModel vm, IServicioAsesor servicio, _, _) = Pestana();
            A.CallTo(() => servicio.Preguntar(A<PreguntaAsesorModel>._, A<CancellationToken>._)).Returns(RespuestaConTres());
            await vm.PreguntarAsync("crema");

            await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)vm.Turnos[0].RespuestasPosibles[1].ResponderCommand).ExecuteAsync(null);

            Assert.AreEqual(2, vm.Turnos.Count);
            Assert.AreEqual("Para la noche", vm.Turnos[1].Pregunta);
        }

        [TestMethod]
        public async Task Pestana_Tope429_ElTextoDeLaApiEnElTurno()
        {
            (AsesorViewModel vm, IServicioAsesor servicio, _, _) = Pestana();
            A.CallTo(() => servicio.Preguntar(A<PreguntaAsesorModel>._, A<CancellationToken>._))
                .ThrowsAsync(new AsesorApiException(429, "BUSCADOR_ASESOR_TOPE", "Ha llegado a las 20 preguntas de hoy."));

            await vm.PreguntarAsync("crema");

            Assert.AreEqual("Ha llegado a las 20 preguntas de hoy.", vm.Turnos[0].Error);
            Assert.IsTrue(vm.PuedeEscribir);
        }

        [TestMethod]
        public async Task Pestana_CharlaCaducada409_LaSiguienteEmpiezaOtra()
        {
            (AsesorViewModel vm, IServicioAsesor servicio, _, _) = Pestana();
            A.CallTo(() => servicio.Preguntar(A<PreguntaAsesorModel>._, A<CancellationToken>._))
                .Returns(RespuestaConTres()).Once()
                .Then.ThrowsAsync(new AsesorApiException(409, "BUSCADOR_ASESOR_CHARLA", "La conversación ha caducado."));
            await vm.PreguntarAsync("crema");
            await vm.PreguntarAsync("y otra cosa");
            Assert.IsNull(vm.Charla);
        }

        [TestMethod]
        public void Pestana_AlLlegarConPregunta_LaLanza()
        {
            (AsesorViewModel vm, IServicioAsesor servicio, _, _) = Pestana();
            A.CallTo(() => servicio.Preguntar(A<PreguntaAsesorModel>._, A<CancellationToken>._)).Returns(RespuestaConTres());

            vm.AlLlegar(new ParametrosNavegacion { { InicioAsesorViewModel.PARAMETRO_PREGUNTA, "crema" } });

            Assert.AreEqual(1, vm.Turnos.Count);
            Assert.AreEqual("crema", vm.Turnos[0].Pregunta);
        }

        [TestMethod]
        public async Task Pestana_Reto_YOtroReto()
        {
            (AsesorViewModel vm, IServicioAsesor servicio, _, _) = Pestana();
            A.CallTo(() => servicio.Reto(A<bool>._)).ReturnsLazily((bool otro) => new RetoAsesorModel
            {
                Mensaje = otro ? 98 : 97,
                Pregunta = "¿Qué recomendaría?",
                Opciones = RespuestaConTres().Opciones,
                PuntosPosibles = 9
            });

            await vm.CargarRetoAsync(otro: false);
            Assert.IsTrue(vm.EnReto);
            Assert.IsTrue(vm.Turnos[0].EsReto);
            Assert.AreEqual(97, vm.Turnos[0].Mensaje);

            vm.OtroRetoCommand.Execute(null);
            await Task.Yield();
            Assert.AreEqual(98, vm.Turnos.Single().Mensaje);

            vm.HacerMiPreguntaCommand.Execute(null);
            Assert.IsFalse(vm.EnReto);
            Assert.AreEqual(0, vm.Turnos.Count);
        }

        [TestMethod]
        public async Task Pestana_SinReto_LoDice()
        {
            (AsesorViewModel vm, IServicioAsesor servicio, _, _) = Pestana();
            A.CallTo(() => servicio.Reto(A<bool>._)).Returns(Task.FromResult<RetoAsesorModel>(null));
            await vm.CargarRetoAsync(otro: false);
            Assert.IsTrue(vm.EnReto);
            StringAssert.StartsWith(vm.TextoSinReto, "Ahora mismo no hay más retos");
        }

        [TestMethod]
        public async Task Pestana_CargarCharla_ConSuValoracion_YSePuedeSeguir()
        {
            (AsesorViewModel vm, IServicioAsesor servicio, _, _) = Pestana();
            Guid id = Guid.Parse("3f2a0000-0000-0000-0000-000000000000");
            A.CallTo(() => servicio.Charla(id)).Returns(new CharlaAsesorModel
            {
                Charla = id,
                Mensajes = new List<MensajeCharlaModel>
                {
                    new MensajeCharlaModel { Mensaje = 128, Pregunta = "crema", Respuesta = RespuestaConTres(), MiValoracion = new MiValoracionModel { FaltaPreguntar = "Edad" } }
                }
            });

            await vm.CargarCharlaAsync(new CharlaResumenModel { Charla = id, Titulo = "crema" });

            Assert.AreEqual(id, vm.Charla);
            Assert.AreEqual("Edad", vm.Turnos.Single().FaltaPreguntar);
        }

        [TestMethod]
        public async Task Pestana_Marcador_SinJuego_SeEsconde()
        {
            (AsesorViewModel vm, IServicioAsesor servicio, _, EstadoAsesor estado) = Pestana();
            estado.ActualizarTotal(3);
            A.CallTo(() => servicio.Marcador()).ThrowsAsync(new AsesorApiException(503, AsesorApiException.CODIGO_JUEGO_SIN_TABLAS, null));
            await vm.AbrirMarcadorAsync();
            Assert.IsFalse(vm.MostrarMarcador);
            Assert.IsFalse(estado.JuegoDisponible);
        }

        [TestMethod]
        public async Task Pestana_PasoEnVivo_SoloElDeSuPeticion()
        {
            IServicioAsesor servicio = A.Fake<IServicioAsesor>();
            var pasos = new PasosFalsos();
            var vm = new AsesorViewModel(servicio, new EstadoAsesor(servicio), A.Fake<IServicioNavegacion>(), pasos,
                (Action<Exception, string>)null, accion => accion());
            var respuesta = new TaskCompletionSource<RespuestaAsesorModel>();
            A.CallTo(() => servicio.Preguntar(A<PreguntaAsesorModel>._, A<CancellationToken>._)).Returns(respuesta.Task);

            Task pregunta = vm.PreguntarAsync("crema");
            TurnoAsesorViewModel turno = vm.Turnos.Single();
            Assert.AreEqual(ReglasPantallaAsesor.TEXTO_PENSANDO, turno.TextoEspera);
            pasos.Llega(new PasoAsesorEnVivo { IdPeticion = "otra", Texto = "No es el suyo" });
            pasos.Llega(new PasoAsesorEnVivo { IdPeticion = turno.IdPeticion, Paso = "BUSCAR", Texto = "Buscando entre 2.453 productos…" });
            Assert.AreEqual("Buscando entre 2.453 productos…", turno.TextoEspera);

            respuesta.SetResult(RespuestaConTres());
            await pregunta;
        }

        private sealed class PasosFalsos : IPasosAsesorEnVivo
        {
            public event EventHandler<PasoAsesorEnVivo> PasoRecibido;
            public void Llega(PasoAsesorEnVivo paso) => PasoRecibido?.Invoke(this, paso);
        }

        [TestMethod]
        public void MenuBar_SoloSiPuede()
        {
            IServicioAsesor servicio = A.Fake<IServicioAsesor>();
            A.CallTo(() => servicio.Puede()).Returns(true);
            var estado = new EstadoAsesor(servicio);
            IServicioNavegacion navegacion = A.Fake<IServicioNavegacion>();
            var vm = new BuscadorMenuBarViewModel(navegacion, estado);
            Assert.IsFalse(vm.PuedeUsarAsesor);
            Assert.IsFalse(vm.AbrirAsesorCommand.CanExecute(null));

            estado.ComprobarAsync().GetAwaiter().GetResult();

            Assert.IsTrue(vm.PuedeUsarAsesor);
            vm.AbrirAsesorCommand.Execute(null);
            A.CallTo(() => navegacion.RequestNavigate("MainRegion", "AsesorView")).MustHaveHappenedOnceExactly();
        }

        #endregion
    }
}

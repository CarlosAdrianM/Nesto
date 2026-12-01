using FakeItEasy;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Models;
using Nesto.Infrastructure.Services;
using Nesto.Infrastructure.Shared;
using Nesto.Modules.Producto;
using Nesto.Modules.Producto.ViewModels;

namespace Producto.Tests
{
    /// <summary>
    /// NestoAPI#645 corte 2 (decisión de Carlos del 15/10/26): Paloma metió los productos de la reposición puntual 81011 en la
    /// caja de la automática 81010. Al leer uno en la 81010, la API avisa (OtraReposicion en la respuesta del POST …/Lecturas)
    /// y la pantalla ofrece «Contarlo en la 81011» o «Dejarlo en esta», sin cortar el lector. Con una API anterior, como siempre.
    /// </summary>
    [TestClass]
    public class RecibirReposicionOtraReposicionTests
    {
        private static readonly Guid ID_RECEPCION = new("5b1d0c1e-51c2-4a51-9b11-810100000001");
        private const string TEXTO_AVISO = "Este producto es de la reposición puntual 81011; ¿lo cuento en esa?";

        private IServicioRecepcionReposiciones _servicio = null!;
        private ISonidosLector _sonidos = null!;
        private RecibirReposicionViewModel _vm = null!;
        private List<LecturaEnCursoRecepcion> _apuntes = null!;
        /// <summary>Los productos que la API dice que son de la 81011 (vacío: API anterior o nada que avisar).</summary>
        private HashSet<string> _deLaOtra = null!;
        private bool _apiAnterior;

        private static RecepcionReposicion Reposicion() => new()
        {
            Tipo = "REPO",
            Documento = "81010",
            Titulo = "Reposición 81010",
            PuedeTerminar = true,
            SeTerminaDesdeAqui = true,
            Lineas = new List<LineaRecepcionReposicion>
            {
                new() { Producto = "17404", Descripcion = "Cera", CodigoBarras = "8411", Cantidad = 2 }
            }
        };

        private LecturasRecepcionReposicion LoQueHayEnElServidor() => new()
        {
            IdRecepcion = ID_RECEPCION,
            Lecturas = _apuntes.Where(a => a.Producto != null)
                .GroupBy(a => a.Producto)
                .Select(g => new LecturaRecepcionReposicion { Producto = g.Key, Cantidad = g.Sum(a => a.Cantidad) })
                .ToList()
        };

        [TestInitialize]
        public void Preparar()
        {
            _apuntes = new List<LecturaEnCursoRecepcion>();
            _deLaOtra = new HashSet<string> { "77777", "88888" };
            _apiAnterior = false;
            _servicio = A.Fake<IServicioRecepcionReposiciones>();
            _sonidos = A.Fake<ISonidosLector>();
            var configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.usuario).Returns("NUEVAVISION\\Andre");
            A.CallTo(() => configuracion.leerParametro(A<string>._, Parametros.Claves.AlmacenPedidoVta)).Returns("ALG");
            A.CallTo(() => _servicio.LeerPendientes(A<string>._, "ALG")).Returns(new List<RecepcionPendiente>
            {
                new() { Tipo = "REPO", Documento = "81010", Titulo = "Reposición 81010", Lineas = 1, Unidades = 2 }
            });
            A.CallTo(() => _servicio.LeerRecepcion(A<string>._, "ALG", "81010")).Returns(Reposicion());
            A.CallTo(() => _servicio.LeerLecturas(A<string>._, "ALG", "81010")).ReturnsLazily(() => Task.FromResult(LoQueHayEnElServidor()));
            A.CallTo(() => _servicio.BuscarProductosPorCodigo(A<string>._, A<string>._))
                .ReturnsLazily((string _, string codigo) => Task.FromResult(new List<ProductoCodigoRecepcion>
                {
                    new() { Producto = codigo, Nombre = "Producto " + codigo }
                }));
            A.CallTo(() => _servicio.GuardarLecturas(A<string>._, "ALG", "81010", A<List<LecturaEnCursoRecepcion>>._, A<string>._))
                .ReturnsLazily((string _, string _, string _, List<LecturaEnCursoRecepcion> lecturas, string _) =>
                {
                    _apuntes.AddRange(lecturas);
                    LecturasRecepcionReposicion respuesta = LoQueHayEnElServidor();
                    LecturaEnCursoRecepcion primera = lecturas.FirstOrDefault(l => l.Cantidad > 0 && l.Producto != null && _deLaOtra.Contains(l.Producto));
                    if (!_apiAnterior && primera != null)
                    {
                        respuesta.OtraReposicion = new OtraReposicionRecepcion
                        {
                            Documento = "81011",
                            Tipo = "Puntual",
                            EsPuntual = true,
                            Origen = "ALC",
                            Destino = "ALG",
                            Producto = primera.Producto,
                            CantidadPendiente = 1,
                            IdCliente = primera.IdCliente,
                            Texto = TEXTO_AVISO
                        };
                    }
                    return Task.FromResult(respuesta);
                });
            _vm = new RecibirReposicionViewModel(_servicio, A.Fake<IServicioDialogos>(), configuracion, _sonidos,
                A.Fake<IServicioNavegacion>(), _ => { }, null, A.Fake<IGruposAlmacenTiempoReal>());
        }

        /// <summary>La API mueve la lectura: un apunte −cantidad en esta y devuelve lo de esta.</summary>
        private void LaApiMueve(bool movida = true)
            => A.CallTo(() => _servicio.MoverLectura(A<string>._, "ALG", "81010", A<Guid>._, "81011"))
                .ReturnsLazily((string _, string _, string _, Guid id, string _) =>
                {
                    LecturaEnCursoRecepcion original = _apuntes.Single(a => a.IdCliente == id);
                    if (movida)
                    {
                        _apuntes.Add(new LecturaEnCursoRecepcion { IdCliente = Guid.NewGuid(), Producto = original.Producto, Cantidad = -original.Cantidad });
                    }
                    return Task.FromResult(new ResultadoMoverLecturaRecepcion
                    {
                        Movida = movida,
                        Producto = original.Producto,
                        Cantidad = original.Cantidad,
                        Documento = "81011",
                        Texto = movida ? "Contado en la reposición puntual 81011." : "Ya estaba contado en la reposición puntual 81011.",
                        Lecturas = LoQueHayEnElServidor()
                    });
                });

        private async Task LeerAsync(string codigo)
        {
            _vm.Lectura = codigo;
            _vm.LeerLecturaCommand.Execute(null);
            await _vm.LecturaProductoEnCurso;
            await _vm.LecturaEtiquetaEnCurso;
            await _vm.EnvioEnCurso;
        }

        private async Task ContarEnLaOtraAsync()
        {
            _vm.ContarEnLaOtraCommand.Execute(null);
            await _vm.MovimientoEnCurso;
        }

        [TestMethod]
        public async Task Leer_ProductoDeOtraReposicion_EnsenaElAvisoConSusBotonesSinCortarElLector()
        {
            await _vm.CargarAsync();

            await LeerAsync("77777");

            Assert.IsTrue(_vm.HayAvisoOtraReposicion);
            Assert.AreEqual(TEXTO_AVISO, _vm.TextoAvisoOtraReposicion);
            Assert.AreEqual("Contarlo en la 81011", _vm.TextoContarEnLaOtra);
            Assert.IsNull(_vm.TextoMasAvisosOtraReposicion);
            Assert.IsTrue(_vm.ContarEnLaOtraCommand.CanExecute(null));
            Assert.IsTrue(_vm.DejarEnEstaCommand.CanExecute(null));
            Assert.AreEqual(1, _vm.Lineas.Single(l => l.Producto == "77777").Leido, "Lo leído ya está apuntado en esta, como siempre");
            A.CallTo(() => _servicio.MoverLectura(A<string>._, A<string>._, A<string>._, A<Guid>._, A<string>._)).MustNotHaveHappened();

            // El lector sigue: la siguiente lectura entra normal con el aviso a la vista
            await LeerAsync("8411");
            Assert.AreEqual(1, _vm.Lineas.Single(l => l.Producto == "17404").Leido);
            Assert.IsTrue(_vm.HayAvisoOtraReposicion);
        }

        [TestMethod]
        public async Task Leer_ConUnaApiAnterior_NoHayAvisoYTodoQuedaComoSiempre()
        {
            _apiAnterior = true;
            await _vm.CargarAsync();

            await LeerAsync("77777");

            Assert.IsFalse(_vm.HayAvisoOtraReposicion);
            Assert.IsNull(_vm.AvisoOtraReposicion);
            Assert.IsNull(_vm.TextoAvisoOtraReposicion);
            Assert.IsFalse(_vm.ContarEnLaOtraCommand.CanExecute(null));
            Assert.IsFalse(_vm.DejarEnEstaCommand.CanExecute(null));
            LineaRecibirReposicion ajena = _vm.Lineas.Single(l => l.Producto == "77777");
            Assert.IsTrue(ajena.NoVenia);
            Assert.AreEqual(1, ajena.Leido);
        }

        [TestMethod]
        public async Task ContarEnLaOtra_LlamaAMoverConElIdDeLaLecturaYPintaLoDeEsta()
        {
            LaApiMueve();
            await _vm.CargarAsync();
            await LeerAsync("77777");
            Guid idLectura = _vm.AvisoOtraReposicion!.IdCliente;

            await ContarEnLaOtraAsync();

            A.CallTo(() => _servicio.MoverLectura(A<string>._, "ALG", "81010", idLectura, "81011")).MustHaveHappenedOnceExactly();
            Assert.IsFalse(_vm.HayAvisoOtraReposicion);
            Assert.AreEqual("Contado en la reposición puntual 81011.", _vm.Mensaje);
            Assert.IsFalse(_vm.Lineas.Any(l => l.Producto == "77777"), "Ya no está en esta: la línea «no venía» se quita");
            Assert.IsFalse(_vm.MoviendoLectura);
        }

        [TestMethod]
        public async Task ContarEnLaOtra_UnReintento_EnsenaElTextoYQuitaElAviso()
        {
            LaApiMueve(movida: false);
            await _vm.CargarAsync();
            await LeerAsync("77777");

            await ContarEnLaOtraAsync();

            Assert.IsFalse(_vm.HayAvisoOtraReposicion);
            Assert.AreEqual("Ya estaba contado en la reposición puntual 81011.", _vm.Mensaje);
        }

        [TestMethod]
        public async Task ContarEnLaOtra_SiLaApiDiceQueNo_EnsenaSuMensajeYDejaElAviso()
        {
            const string motivo = "La reposición 81011 ya no está en curso: se ha terminado o descartado.";
            A.CallTo(() => _servicio.MoverLectura(A<string>._, A<string>._, A<string>._, A<Guid>._, A<string>._))
                .ThrowsAsync(new RecepcionReposicionException(motivo));
            await _vm.CargarAsync();
            await LeerAsync("77777");

            await ContarEnLaOtraAsync();

            Assert.AreEqual(motivo, _vm.Mensaje);
            Assert.IsTrue(_vm.HayAvisoOtraReposicion, "El aviso se queda para dejarlo en esta o volver a intentarlo");
            Assert.IsTrue(_vm.ContarEnLaOtraCommand.CanExecute(null));
            Assert.AreEqual(1, _vm.Lineas.Single(l => l.Producto == "77777").Leido);
        }

        [TestMethod]
        public async Task ContarEnLaOtra_DobleClic_SoloMueveUnaVez()
        {
            var respuesta = new TaskCompletionSource<ResultadoMoverLecturaRecepcion>();
            A.CallTo(() => _servicio.MoverLectura(A<string>._, A<string>._, A<string>._, A<Guid>._, A<string>._)).Returns(respuesta.Task);
            await _vm.CargarAsync();
            await LeerAsync("77777");

            _vm.ContarEnLaOtraCommand.Execute(null);
            Task primero = _vm.MovimientoEnCurso;
            Assert.IsFalse(_vm.ContarEnLaOtraCommand.CanExecute(null), "Mientras se mueve, el botón no se puede pulsar");
            Assert.IsFalse(_vm.DejarEnEstaCommand.CanExecute(null));
            _vm.ContarEnLaOtraCommand.Execute(null);
            respuesta.SetResult(new ResultadoMoverLecturaRecepcion { Movida = true, Documento = "81011", Texto = "Contado en la reposición puntual 81011." });
            await primero;
            await _vm.MovimientoEnCurso;

            A.CallTo(() => _servicio.MoverLectura(A<string>._, A<string>._, A<string>._, A<Guid>._, A<string>._)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task DejarEnEsta_SoloQuitaElAviso()
        {
            await _vm.CargarAsync();
            await LeerAsync("77777");

            _vm.DejarEnEstaCommand.Execute(null);

            Assert.IsFalse(_vm.HayAvisoOtraReposicion);
            A.CallTo(() => _servicio.MoverLectura(A<string>._, A<string>._, A<string>._, A<Guid>._, A<string>._)).MustNotHaveHappened();
            LineaRecibirReposicion ajena = _vm.Lineas.Single(l => l.Producto == "77777");
            Assert.IsTrue(ajena.NoVenia, "Se queda como un producto que no venía: diferencia al terminar, como siempre");
            Assert.AreEqual(1, ajena.Leido);
        }

        [TestMethod]
        public async Task VariosAvisosSeguidos_SeContestanDeUnoEnUnoSinPerderNinguno()
        {
            LaApiMueve();
            await _vm.CargarAsync();

            await LeerAsync("77777");
            await LeerAsync("88888");

            Assert.AreEqual(2, _vm.AvisosOtraReposicionPendientes);
            Assert.AreEqual("77777", _vm.AvisoOtraReposicion!.Producto, "Primero el más antiguo");
            Assert.AreEqual("(y 1 aviso más después de este)", _vm.TextoMasAvisosOtraReposicion);

            await ContarEnLaOtraAsync();

            Assert.AreEqual(1, _vm.AvisosOtraReposicionPendientes);
            Assert.AreEqual("88888", _vm.AvisoOtraReposicion!.Producto);
            Assert.IsNull(_vm.TextoMasAvisosOtraReposicion);

            _vm.DejarEnEstaCommand.Execute(null);

            Assert.IsFalse(_vm.HayAvisoOtraReposicion);
            Assert.IsFalse(_vm.Lineas.Any(l => l.Producto == "77777"));
            Assert.AreEqual(1, _vm.Lineas.Single(l => l.Producto == "88888").Leido);
        }
    }
}

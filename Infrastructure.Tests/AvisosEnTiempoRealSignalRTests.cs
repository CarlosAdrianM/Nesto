using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Infrastructure.Tests
{
    /// <summary>
    /// NestoAPI#536: avisos en tiempo real por SignalR para la campana. La conexión va detrás de
    /// <see cref="IConexionAvisos"/> y las esperas son inyectadas: los tests no tocan red ni relojes.
    /// </summary>
    [TestClass]
    public class AvisosEnTiempoRealSignalRTests
    {
        private static readonly TimeSpan TIMEOUT = TimeSpan.FromSeconds(10);

        private sealed class ConexionFalsa : IConexionAvisos
        {
            public string Token;
            public Exception FalloAlIniciar;
            public readonly TaskCompletionSource<bool> Iniciada = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            public bool Liberada;

            public event EventHandler HayNotificacionesNuevas;
            public event EventHandler Reconectando;
            public event EventHandler Reconectada;
            public event EventHandler Cerrada;

            public Task Iniciar()
            {
                if (FalloAlIniciar != null)
                {
                    return Task.FromException(FalloAlIniciar);
                }
                _ = Iniciada.TrySetResult(true);
                return Task.CompletedTask;
            }

            // Ariadna#51: los grupos del almacén
            public event EventHandler<string> GrupoHaCambiado;
            public string IdConexion => "conexion-1";
            public readonly ConcurrentQueue<string> Entradas = new ConcurrentQueue<string>();
            public readonly ConcurrentQueue<string> Salidas = new ConcurrentQueue<string>();
            public readonly TaskCompletionSource<bool> HaEntrado = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            public Task<bool> EntrarEnGrupo(string grupo, string dispositivo)
            {
                Entradas.Enqueue(grupo);
                _ = HaEntrado.TrySetResult(true);
                return Task.FromResult(true);
            }

            public Task SalirDeGrupo(string grupo)
            {
                Salidas.Enqueue(grupo);
                return Task.CompletedTask;
            }

            public void CambiaElGrupo(string grupo) => GrupoHaCambiado?.Invoke(this, grupo);

            // Nesto#642: el pedido abierto en el detalle
            public event EventHandler<PedidoCambiadoAviso> PedidoCambiado;
            public void CambiaElPedido(PedidoCambiadoAviso aviso) => PedidoCambiado?.Invoke(this, aviso);

            // Nesto#589: el escáner remoto
            public event EventHandler<LecturaEscanerRemoto> LecturaEscanerRemoto;
            public readonly ConcurrentQueue<(string Equipo, bool ConFoco)> Actividades = new ConcurrentQueue<(string, bool)>();
            public readonly TaskCompletionSource<bool> SeHaPresentado = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            public Exception FalloAlPresentarse;

            public Task<bool> ActividadEscanerRemoto(string equipo, bool conFoco)
            {
                Actividades.Enqueue((equipo, conFoco));
                _ = SeHaPresentado.TrySetResult(true);
                return FalloAlPresentarse != null ? Task.FromException<bool>(FalloAlPresentarse) : Task.FromResult(true);
            }

            public void LlegaLectura(LecturaEscanerRemoto lectura) => LecturaEscanerRemoto?.Invoke(this, lectura);

            // Nesto#593: las notificaciones urgentes
            public event EventHandler NotificacionUrgente;
            public event EventHandler<NotificacionResuelta> NotificacionResuelta;
            public void LlegaUrgente() => NotificacionUrgente?.Invoke(this, EventArgs.Empty);
            public void LlegaResuelta(NotificacionResuelta resuelta) => NotificacionResuelta?.Invoke(this, resuelta);

            // Buscador asesor: los pasos de la pregunta en curso
            public event EventHandler<PasoAsesorTiempoReal> PasoAsesor;
            public void LlegaPasoAsesor(PasoAsesorTiempoReal paso) => PasoAsesor?.Invoke(this, paso);

            public void LlegaAviso() => HayNotificacionesNuevas?.Invoke(this, EventArgs.Empty);
            public void PierdeLaConexion() => Reconectando?.Invoke(this, EventArgs.Empty);
            public void Reconecta() => Reconectada?.Invoke(this, EventArgs.Empty);
            public void SeCierra() => Cerrada?.Invoke(this, EventArgs.Empty);
            public void Dispose() => Liberada = true;
        }

        private static IServicioAutenticacion AutenticacionCon(params string[] tokens)
        {
            var auth = A.Fake<IServicioAutenticacion>();
            int llamada = 0;
            A.CallTo(() => auth.ObtenerTokenValidoAsync())
                .ReturnsLazily(() => Task.FromResult(tokens[Math.Min(Interlocked.Increment(ref llamada), tokens.Length) - 1]));
            return auth;
        }

        /// <summary>Las esperas de revisión del token no terminan nunca (salvo cancelación).</summary>
        private static Task EsperaInfinita(CancellationToken ct) => Task.Delay(Timeout.Infinite, ct);

        [TestMethod]
        public async Task Urgentes_AlConectar_AlReconectar_YConElAvisoDelServidor_SeMiranLasPendientes_YLaResueltaLlega()
        {
            // Nesto#593 (NestoAPI#775)
            var conexion = new ConexionFalsa();
            var avisos = new AvisosEnTiempoRealSignalR("http://api/signalr", AutenticacionCon("t1"),
                (url, token) => conexion, (espera, ct) => EsperaInfinita(ct), null);
            int urgentes = 0;
            var resueltas = new ConcurrentQueue<NotificacionResuelta>();
            avisos.HayNotificacionUrgente += (s, e) => Interlocked.Increment(ref urgentes);
            avisos.NotificacionResuelta += (s, r) => resueltas.Enqueue(r);

            avisos.Iniciar();
            await conexion.SeHaPresentado.Task.WaitAsync(TIMEOUT);
            await Task.Delay(50);
            Assert.AreEqual(1, urgentes, "Al conectar (al abrir Nesto) se miran las pendientes");

            conexion.LlegaUrgente();
            conexion.Reconecta();
            conexion.LlegaResuelta(new NotificacionResuelta { Tipo = "AutorizacionReembolsoReparto", Referencia = "12", Respondio = "Laura", Resultado = "Autorizada" });
            conexion.LlegaResuelta(null);
            await Task.Delay(50);

            Assert.AreEqual(3, urgentes);
            Assert.AreEqual(1, resueltas.Count);
            Assert.IsTrue(resueltas.TryPeek(out NotificacionResuelta r));
            Assert.AreEqual("12", r.Referencia);
            avisos.Detener();
        }

        [TestMethod]
        public async Task EscanerRemoto_AlConectarSePresentaConElEquipoYSiTieneElFoco()
        {
            var conexion = new ConexionFalsa();
            var avisos = new AvisosEnTiempoRealSignalR("http://api/signalr", AutenticacionCon("t1"),
                (url, token) => conexion, (espera, ct) => EsperaInfinita(ct), null)
            { Equipo = "RDS2016" };

            avisos.NotificarActividad(true); // la ventana ya estaba delante antes de conectar
            avisos.Iniciar();
            await conexion.SeHaPresentado.Task.WaitAsync(TIMEOUT);

            CollectionAssert.AreEqual(new[] { ("RDS2016", true) }, conexion.Actividades.ToArray());
            avisos.Detener();
        }

        [TestMethod]
        public async Task EscanerRemoto_AlActivarseLaVentanaLoDiceYAlPerderElFocoNo()
        {
            var conexion = new ConexionFalsa();
            var avisos = new AvisosEnTiempoRealSignalR("http://api/signalr", AutenticacionCon("t1"),
                (url, token) => conexion, (espera, ct) => EsperaInfinita(ct), null)
            { Equipo = "RDS2016" };
            avisos.Iniciar();
            await conexion.SeHaPresentado.Task.WaitAsync(TIMEOUT);

            avisos.NotificarActividad(false);
            avisos.NotificarActividad(true);
            await Task.Delay(50);

            CollectionAssert.AreEqual(new[] { ("RDS2016", false), ("RDS2016", true) }, conexion.Actividades.ToArray(),
                "Al conectar sin foco se presenta con false; perder el foco no se dice; activarse, sí");
            avisos.Detener();
        }

        [TestMethod]
        public async Task EscanerRemoto_TrasRecuperarLaConexionSeVuelveAPresentar()
        {
            var conexion = new ConexionFalsa();
            var avisos = new AvisosEnTiempoRealSignalR("http://api/signalr", AutenticacionCon("t1"),
                (url, token) => conexion, (espera, ct) => EsperaInfinita(ct), null)
            { Equipo = "RDS2016" };
            avisos.Iniciar();
            await conexion.SeHaPresentado.Task.WaitAsync(TIMEOUT);

            conexion.Reconecta();
            await Task.Delay(50);

            Assert.AreEqual(2, conexion.Actividades.Count);
            avisos.Detener();
        }

        [TestMethod]
        public async Task EscanerRemoto_UnaApiSinElMetodo_NoTumbaLaConexion()
        {
            var conexion = new ConexionFalsa { FalloAlPresentarse = new InvalidOperationException("Method not found") };
            var avisos = new AvisosEnTiempoRealSignalR("http://api/signalr", AutenticacionCon("t1"),
                (url, token) => conexion, (espera, ct) => EsperaInfinita(ct), null);
            int recibidos = 0;
            avisos.HayNotificacionesNuevas += (s, e) => Interlocked.Increment(ref recibidos);

            avisos.Iniciar();
            await conexion.SeHaPresentado.Task.WaitAsync(TIMEOUT);
            await Task.Delay(50);
            conexion.LlegaAviso();

            Assert.AreEqual(EstadoConexionTiempoReal.Conectado, avisos.Estado);
            Assert.AreEqual(1, recibidos, "La campana sigue funcionando");
            avisos.Detener();
        }

        [TestMethod]
        public async Task PasoAsesor_LlegaElPasoConSuPeticionYUnoSinPeticionNo()
        {
            var conexion = new ConexionFalsa();
            var avisos = new AvisosEnTiempoRealSignalR("http://api/signalr", AutenticacionCon("t1"),
                (url, token) => conexion, (espera, ct) => EsperaInfinita(ct), null);
            var recibidos = new ConcurrentQueue<PasoAsesorTiempoReal>();
            ((IPasosAsesorTiempoReal)avisos).PasoAsesor += (s, p) => recibidos.Enqueue(p);
            avisos.Iniciar();
            await conexion.SeHaPresentado.Task.WaitAsync(TIMEOUT);

            conexion.LlegaPasoAsesor(new PasoAsesorTiempoReal { IdPeticion = "b1f0", Paso = "BUSCAR", Texto = "Buscando entre 2.453 productos…" });
            conexion.LlegaPasoAsesor(new PasoAsesorTiempoReal { IdPeticion = " ", Paso = "ELEGIR" });
            conexion.LlegaPasoAsesor(null);

            Assert.AreEqual(1, recibidos.Count);
            Assert.IsTrue(recibidos.TryPeek(out PasoAsesorTiempoReal primero));
            Assert.AreEqual("Buscando entre 2.453 productos…", primero.Texto);
            avisos.Detener();
        }

        [TestMethod]
        public async Task EscanerRemoto_LaLecturaDelServidorLlegaYUnaVaciaNo()
        {
            var conexion = new ConexionFalsa();
            var avisos = new AvisosEnTiempoRealSignalR("http://api/signalr", AutenticacionCon("t1"),
                (url, token) => conexion, (espera, ct) => EsperaInfinita(ct), null);
            var recibidas = new ConcurrentQueue<LecturaEscanerRemoto>();
            avisos.LecturaRecibida += (s, l) => recibidas.Enqueue(l);
            avisos.Iniciar();
            await conexion.SeHaPresentado.Task.WaitAsync(TIMEOUT);

            conexion.LlegaLectura(new LecturaEscanerRemoto { Codigo = "8412345678901", ClaveIdempotencia = "k1", Usuario = "Alfredo" });
            conexion.LlegaLectura(new LecturaEscanerRemoto { Codigo = "  " });
            conexion.LlegaLectura(null);

            Assert.AreEqual(1, recibidas.Count);
            Assert.IsTrue(recibidas.TryPeek(out LecturaEscanerRemoto primera));
            Assert.AreEqual("8412345678901", primera.Codigo);
            avisos.Detener();
        }

        [TestMethod]
        public void EscanerRemoto_SinConexion_NotificarActividadNoLanza()
        {
            var avisos = new AvisosEnTiempoRealSignalR("http://api/signalr", AutenticacionCon("t1"),
                (url, token) => new ConexionFalsa(), (espera, ct) => EsperaInfinita(ct), null);

            avisos.NotificarActividad(true);
            avisos.NotificarActividad(false);
        }

        [TestMethod]
        public void FiltroLecturasRepetidas_LaMismaClaveSoloUnaVezYSinClaveSiempre()
        {
            var filtro = new FiltroLecturasRepetidas();

            Assert.IsTrue(filtro.EsNueva("k1"));
            Assert.IsFalse(filtro.EsNueva("k1"));
            Assert.IsFalse(filtro.EsNueva(" k1 "));
            Assert.IsTrue(filtro.EsNueva("k2"));
            Assert.IsTrue(filtro.EsNueva(null));
            Assert.IsTrue(filtro.EsNueva(null));
        }

        [TestMethod]
        public void FiltroLecturasRepetidas_OlvidaLasMasAntiguas()
        {
            var filtro = new FiltroLecturasRepetidas();
            for (int i = 0; i <= FiltroLecturasRepetidas.MAXIMO; i++)
            {
                Assert.IsTrue(filtro.EsNueva("k" + i));
            }

            Assert.IsTrue(filtro.EsNueva("k0"), "La primera ya se ha olvidado");
            Assert.IsFalse(filtro.EsNueva("k" + FiltroLecturasRepetidas.MAXIMO));
        }

        [TestMethod]
        public void EsperaTrasFallos_CreceHastaCincoMinutosYSeQuedaAhi()
        {
            var esperadas = new[] { 5, 15, 30, 60, 120, 300, 300, 300 }.Select(s => TimeSpan.FromSeconds(s)).ToArray();
            for (int fallos = 1; fallos <= esperadas.Length; fallos++)
            {
                Assert.AreEqual(esperadas[fallos - 1], AvisosEnTiempoRealSignalR.EsperaTrasFallos(fallos), $"fallos = {fallos}");
            }
            Assert.AreEqual(AvisosEnTiempoRealSignalR.ESPERA_MAXIMA, AvisosEnTiempoRealSignalR.EsperaTrasFallos(1000));
            Assert.AreEqual(TimeSpan.Zero, AvisosEnTiempoRealSignalR.EsperaTrasFallos(0));
        }

        [TestMethod]
        public void UrlDelHub_CuelgaDeLaRaizDelSitioDeLaApi()
        {
            Assert.AreEqual("http://api.nuevavision.es/signalr", AvisosEnTiempoRealSignalR.UrlDelHub("http://api.nuevavision.es/api/"));
            Assert.AreEqual("http://localhost:53364/signalr", AvisosEnTiempoRealSignalR.UrlDelHub("http://localhost:53364/api/"));
        }

        [TestMethod]
        public async Task SiNoConecta_ReintentaConEsperasCrecientesYSoloRegistraUnErrorCuandoDura()
        {
            var esperas = new List<TimeSpan>();
            var errores = new ConcurrentBag<Exception>();
            var conexiones = new ConcurrentBag<ConexionFalsa>();
            var avisos = new AvisosEnTiempoRealSignalR("http://api/signalr", AutenticacionCon("t1"),
                (url, token) =>
                {
                    var c = new ConexionFalsa { Token = token, FalloAlIniciar = new InvalidOperationException("sin servidor") };
                    conexiones.Add(c);
                    return c;
                },
                (espera, ct) =>
                {
                    esperas.Add(espera);
                    // A la octava espera se corta el bucle (como si se cerrase Nesto).
                    return esperas.Count >= 8 ? Task.FromCanceled(new CancellationToken(true)) : Task.CompletedTask;
                },
                errores.Add);

            avisos.Iniciar();
            await avisos.BucleEnCurso.WaitAsync(TIMEOUT);

            CollectionAssert.AreEqual(new[] { 5, 15, 30, 60, 120, 300, 300, 300 }.Select(s => TimeSpan.FromSeconds(s)).ToList(), esperas);
            Assert.AreEqual(1, errores.Count, "Un único error por sesión, aunque falle muchas veces");
            Assert.IsTrue(conexiones.All(c => c.Liberada), "Cada conexión fallida se libera");
            Assert.IsTrue(conexiones.All(c => c.Token == "t1"));
        }

        [TestMethod]
        public async Task SiFallaPocasVeces_NoRegistraNada()
        {
            var errores = new ConcurrentBag<Exception>();
            int esperas = 0;
            var avisos = new AvisosEnTiempoRealSignalR("http://api/signalr", AutenticacionCon("t1"),
                (url, token) => new ConexionFalsa { FalloAlIniciar = new InvalidOperationException("sin servidor") },
                (espera, ct) => ++esperas >= 3 ? Task.FromCanceled(new CancellationToken(true)) : Task.CompletedTask,
                errores.Add);

            avisos.Iniciar();
            await avisos.BucleEnCurso.WaitAsync(TIMEOUT);

            Assert.AreEqual(0, errores.Count);
        }

        [TestMethod]
        public async Task GrupoDelAlmacen_AlConectarEntraEnElYSusAvisosLlegan()
        {
            // Ariadna#51: la pantalla entra en el grupo de la recepción antes de que haya conexión; al conectar se entra
            var conexion = new ConexionFalsa();
            var avisos = new AvisosEnTiempoRealSignalR("http://api/signalr", AutenticacionCon("t1"),
                (url, token) => conexion, (espera, ct) => EsperaInfinita(ct), null);
            var cambiados = new ConcurrentQueue<string>();
            avisos.GrupoHaCambiado += (s, grupo) => cambiados.Enqueue(grupo);
            string grupo = GruposAlmacen.Recepcion("repo", " 81119 ", "rei");
            Assert.AreEqual("recepcion:REPO:81119:REI", grupo);

            avisos.EntrarEnGrupo(grupo);
            avisos.Iniciar();
            await conexion.HaEntrado.Task.WaitAsync(TIMEOUT);
            conexion.CambiaElGrupo(grupo);

            CollectionAssert.AreEqual(new[] { grupo }, conexion.Entradas.ToArray());
            CollectionAssert.AreEqual(new[] { grupo }, cambiados.ToArray(), "Conectar la primera vez no avisa; el cambio, sí");
            avisos.Detener();
        }

        [TestMethod]
        public async Task PedidoCambiado_EntraEnElGrupoDelPedidoYElAvisoLlegaConSusDatos()
        {
            // Nesto#642 (NestoAPI#873): el detalle del pedido entra en «Pedido:1:929555» y recibe «pedidoCambiado»
            var conexion = new ConexionFalsa();
            var avisos = new AvisosEnTiempoRealSignalR("http://api/signalr", AutenticacionCon("t1"),
                (url, token) => conexion, (espera, ct) => EsperaInfinita(ct), null);
            var recibidos = new ConcurrentQueue<PedidoCambiadoAviso>();
            avisos.PedidoCambiado += (s, aviso) => recibidos.Enqueue(aviso);
            string grupo = GruposAlmacen.Pedido(" 1 ", 929555);
            Assert.AreEqual("Pedido:1:929555", grupo);

            avisos.EntrarEnGrupo(grupo);
            avisos.Iniciar();
            await conexion.HaEntrado.Task.WaitAsync(TIMEOUT);
            var aviso = new PedidoCambiadoAviso { Empresa = "1", Pedido = 929555, Usuario = "Aida", Version = "v2" };
            conexion.CambiaElPedido(aviso);

            CollectionAssert.AreEqual(new[] { grupo }, conexion.Entradas.ToArray());
            Assert.AreSame(aviso, recibidos.Single());
            avisos.Detener();
        }

        [TestMethod]
        public async Task PedidoCambiado_SiQuienEscuchaFalla_NoTumbaLaConexion()
        {
            var conexion = new ConexionFalsa();
            var avisos = new AvisosEnTiempoRealSignalR("http://api/signalr", AutenticacionCon("t1"),
                (url, token) => conexion, (espera, ct) => EsperaInfinita(ct), null);
            avisos.PedidoCambiado += (s, aviso) => throw new InvalidOperationException("la pantalla falla");
            avisos.EntrarEnGrupo(GruposAlmacen.Pedido("1", 929555));
            avisos.Iniciar();
            await conexion.HaEntrado.Task.WaitAsync(TIMEOUT);

            conexion.CambiaElPedido(new PedidoCambiadoAviso { Empresa = "1", Pedido = 929555 });

            Assert.AreEqual(EstadoConexionTiempoReal.Conectado, avisos.Estado);
            avisos.Detener();
        }

        [TestMethod]
        public async Task GrupoDelAlmacen_TrasPerderLaConexion_VuelveAEntrarYAvisaPorLoQuePudoPerderse()
        {
            var primera = new ConexionFalsa();
            var segunda = new ConexionFalsa();
            var cola = new Queue<ConexionFalsa>(new[] { primera, segunda });
            var avisos = new AvisosEnTiempoRealSignalR("http://api/signalr", AutenticacionCon("t1"),
                (url, token) => cola.Dequeue(),
                (espera, ct) => espera == AvisosEnTiempoRealSignalR.INTERVALO_REVISION_TOKEN ? EsperaInfinita(ct) : Task.CompletedTask, null);
            var avisado = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            avisos.GrupoHaCambiado += (s, grupo) => avisado.TrySetResult(grupo);

            avisos.EntrarEnGrupo("recepcion:REPO:81119:REI");
            avisos.Iniciar();
            await primera.HaEntrado.Task.WaitAsync(TIMEOUT);
            primera.SeCierra();
            await segunda.HaEntrado.Task.WaitAsync(TIMEOUT);

            Assert.AreEqual("recepcion:REPO:81119:REI", await avisado.Task.WaitAsync(TIMEOUT));
            CollectionAssert.AreEqual(new[] { "recepcion:REPO:81119:REI" }, segunda.Entradas.ToArray());
            avisos.Detener();
        }

        [TestMethod]
        public void GrupoDelAlmacen_DosPantallasEnElMismo_SoloSaleCuandoSalenLasDos()
        {
            var avisos = new AvisosEnTiempoRealSignalR("http://api/signalr", AutenticacionCon("t1"),
                (url, token) => new ConexionFalsa(), (espera, ct) => EsperaInfinita(ct), null);

            avisos.EntrarEnGrupo("recepcion:REPO:81119:REI");
            avisos.EntrarEnGrupo("recepcion:REPO:81119:REI");
            avisos.SalirDeGrupo("recepcion:REPO:81119:REI");
            CollectionAssert.AreEqual(new[] { "recepcion:REPO:81119:REI" }, avisos.Grupos.ToArray());
            avisos.SalirDeGrupo("recepcion:REPO:81119:REI");
            Assert.AreEqual(0, avisos.Grupos.Count);
        }

        [TestMethod]
        public async Task AvisoDelServidor_DisparaHayNotificacionesNuevas()
        {
            var conexion = new ConexionFalsa();
            var avisos = new AvisosEnTiempoRealSignalR("http://api/signalr", AutenticacionCon("t1"),
                (url, token) => { conexion.Token = token; return conexion; },
                (espera, ct) => EsperaInfinita(ct), null);
            int recibidos = 0;
            avisos.HayNotificacionesNuevas += (s, e) => Interlocked.Increment(ref recibidos);

            avisos.Iniciar();
            await conexion.Iniciada.Task.WaitAsync(TIMEOUT);
            Assert.AreEqual(0, recibidos, "Conectar la primera vez no avisa (la campana ya refresca al arrancar)");

            conexion.LlegaAviso();

            Assert.AreEqual(1, recibidos);
            Assert.AreEqual("t1", conexion.Token);
            avisos.Detener();
            Assert.IsTrue(conexion.Liberada, "Al detener se cierra la conexión");
        }

        [TestMethod]
        public async Task SiSignalRReconectaSolo_AvisaPorLoQuePudoPerderse()
        {
            var conexion = new ConexionFalsa();
            var avisos = new AvisosEnTiempoRealSignalR("http://api/signalr", AutenticacionCon("t1"),
                (url, token) => conexion, (espera, ct) => EsperaInfinita(ct), null);
            int recibidos = 0;
            avisos.HayNotificacionesNuevas += (s, e) => Interlocked.Increment(ref recibidos);

            avisos.Iniciar();
            await conexion.Iniciada.Task.WaitAsync(TIMEOUT);
            conexion.Reconecta();

            Assert.AreEqual(1, recibidos);
            avisos.Detener();
        }

        [TestMethod]
        public async Task SiLaConexionSeCierra_EsperaCincoSegundosReconectaYAvisa()
        {
            var primera = new ConexionFalsa();
            var segunda = new ConexionFalsa();
            var cola = new Queue<ConexionFalsa>(new[] { primera, segunda });
            var esperas = new ConcurrentQueue<TimeSpan>();
            var avisos = new AvisosEnTiempoRealSignalR("http://api/signalr", AutenticacionCon("t1"),
                (url, token) => cola.Dequeue(),
                (espera, ct) =>
                {
                    if (espera == AvisosEnTiempoRealSignalR.INTERVALO_REVISION_TOKEN)
                    {
                        return EsperaInfinita(ct);
                    }
                    esperas.Enqueue(espera);
                    return Task.CompletedTask;
                }, null);
            var avisado = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            avisos.HayNotificacionesNuevas += (s, e) => avisado.TrySetResult(true);

            avisos.Iniciar();
            await primera.Iniciada.Task.WaitAsync(TIMEOUT);
            primera.SeCierra();
            await segunda.Iniciada.Task.WaitAsync(TIMEOUT);
            await avisado.Task.WaitAsync(TIMEOUT);

            CollectionAssert.AreEqual(new[] { TimeSpan.FromSeconds(5) }, esperas.ToArray());
            Assert.IsTrue(primera.Liberada);
            avisos.Detener();
        }

        [TestMethod]
        public async Task SiElTokenSeRenueva_ReconectaConElNuevo()
        {
            var primera = new ConexionFalsa();
            var segunda = new ConexionFalsa();
            var cola = new Queue<ConexionFalsa>(new[] { primera, segunda });
            int revisiones = 0;
            // 1ª llamada: conectar (t1); 2ª: revisión del token (t2, renovado); 3ª: reconectar (t2).
            var avisos = new AvisosEnTiempoRealSignalR("http://api/signalr", AutenticacionCon("t1", "t2"),
                (url, token) => { var c = cola.Dequeue(); c.Token = token; return c; },
                (espera, ct) => Interlocked.Increment(ref revisiones) == 1 ? Task.CompletedTask : EsperaInfinita(ct),
                null);

            avisos.Iniciar();
            await segunda.Iniciada.Task.WaitAsync(TIMEOUT);

            Assert.AreEqual("t1", primera.Token);
            Assert.IsTrue(primera.Liberada, "La conexión con el token viejo se cierra");
            Assert.AreEqual("t2", segunda.Token);
            avisos.Detener();
        }

        // ---- Nesto#492: estado de la conexión (la raya de la ventana principal) ----

        private static void EsperarEstado(AvisosEnTiempoRealSignalR avisos, EstadoConexionTiempoReal esperado)
        {
            Assert.IsTrue(SpinWait.SpinUntil(() => avisos.Estado == esperado, TIMEOUT),
                $"Se esperaba {esperado} y está en {avisos.Estado}");
        }

        [TestMethod]
        public void Estado_SinIniciar_EsDesactivado()
        {
            var avisos = new AvisosEnTiempoRealSignalR("http://api/signalr", AutenticacionCon("t1"),
                (url, token) => new ConexionFalsa(), (espera, ct) => EsperaInfinita(ct), null);

            Assert.AreEqual(EstadoConexionTiempoReal.Desactivado, avisos.Estado);
            Assert.AreEqual(EstadoConexionTiempoReal.Desactivado, new AvisosEnTiempoRealNulo().Estado);
        }

        [TestMethod]
        public async Task Estado_AlConectar_PasaDeConectandoAConectadoYAlDetenerADesactivado()
        {
            var conexion = new ConexionFalsa();
            var estados = new ConcurrentQueue<EstadoConexionTiempoReal>();
            var avisos = new AvisosEnTiempoRealSignalR("http://api/signalr", AutenticacionCon("t1"),
                (url, token) => conexion, (espera, ct) => EsperaInfinita(ct), null);
            avisos.EstadoCambiado += (s, e) => estados.Enqueue(avisos.Estado);

            avisos.Iniciar();
            await conexion.Iniciada.Task.WaitAsync(TIMEOUT);
            EsperarEstado(avisos, EstadoConexionTiempoReal.Conectado);
            avisos.Detener();

            CollectionAssert.AreEqual(new[] { EstadoConexionTiempoReal.Conectando, EstadoConexionTiempoReal.Conectado, EstadoConexionTiempoReal.Desactivado },
                estados.ToArray());
        }

        [TestMethod]
        public async Task Estado_SiSignalRPierdeLaConexion_ReintentandoYAlRecuperarla_Conectado()
        {
            var conexion = new ConexionFalsa();
            var avisos = new AvisosEnTiempoRealSignalR("http://api/signalr", AutenticacionCon("t1"),
                (url, token) => conexion, (espera, ct) => EsperaInfinita(ct), null);

            avisos.Iniciar();
            await conexion.Iniciada.Task.WaitAsync(TIMEOUT);
            EsperarEstado(avisos, EstadoConexionTiempoReal.Conectado);

            conexion.PierdeLaConexion();
            Assert.AreEqual(EstadoConexionTiempoReal.Reintentando, avisos.Estado);

            conexion.Reconecta();
            Assert.AreEqual(EstadoConexionTiempoReal.Conectado, avisos.Estado);
            avisos.Detener();
        }

        [TestMethod]
        public async Task Estado_SiNoConsigueConectar_Reintentando()
        {
            var primerReintento = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var avisos = new AvisosEnTiempoRealSignalR("http://api/signalr", AutenticacionCon("t1"),
                (url, token) => new ConexionFalsa { FalloAlIniciar = new InvalidOperationException("sin servidor") },
                (espera, ct) =>
                {
                    _ = primerReintento.TrySetResult(true);
                    return EsperaInfinita(ct);
                }, null);

            avisos.Iniciar();
            await primerReintento.Task.WaitAsync(TIMEOUT);

            Assert.AreEqual(EstadoConexionTiempoReal.Reintentando, avisos.Estado);
            avisos.Detener();
            Assert.AreEqual(EstadoConexionTiempoReal.Desactivado, avisos.Estado);
        }

        [TestMethod]
        public async Task Estado_SiLaConexionSeCierraYVuelve_ReintentandoYLuegoConectado()
        {
            var primera = new ConexionFalsa();
            var segunda = new ConexionFalsa();
            var cola = new Queue<ConexionFalsa>(new[] { primera, segunda });
            var puedeReconectar = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var avisos = new AvisosEnTiempoRealSignalR("http://api/signalr", AutenticacionCon("t1"),
                (url, token) => cola.Dequeue(),
                (espera, ct) => espera == AvisosEnTiempoRealSignalR.INTERVALO_REVISION_TOKEN
                    ? EsperaInfinita(ct)
                    : puedeReconectar.Task,
                null);

            avisos.Iniciar();
            await primera.Iniciada.Task.WaitAsync(TIMEOUT);
            primera.SeCierra();
            EsperarEstado(avisos, EstadoConexionTiempoReal.Reintentando);

            _ = puedeReconectar.TrySetResult(true);
            await segunda.Iniciada.Task.WaitAsync(TIMEOUT);
            EsperarEstado(avisos, EstadoConexionTiempoReal.Conectado);
            avisos.Detener();
        }

        [TestMethod]
        public async Task Estado_AlRenovarElToken_NoPasaPorReintentandoYLaConexionViejaNoLoPisa()
        {
            var primera = new ConexionFalsa();
            var segunda = new ConexionFalsa();
            var cola = new Queue<ConexionFalsa>(new[] { primera, segunda });
            int revisiones = 0;
            var estados = new ConcurrentQueue<EstadoConexionTiempoReal>();
            var avisos = new AvisosEnTiempoRealSignalR("http://api/signalr", AutenticacionCon("t1", "t2"),
                (url, token) => { var c = cola.Dequeue(); c.Token = token; return c; },
                (espera, ct) => Interlocked.Increment(ref revisiones) == 1 ? Task.CompletedTask : EsperaInfinita(ct),
                null);
            avisos.EstadoCambiado += (s, e) => estados.Enqueue(avisos.Estado);

            avisos.Iniciar();
            await segunda.Iniciada.Task.WaitAsync(TIMEOUT);
            EsperarEstado(avisos, EstadoConexionTiempoReal.Conectado);
            primera.PierdeLaConexion();

            Assert.AreEqual(EstadoConexionTiempoReal.Conectado, avisos.Estado, "La conexión sustituida no cambia el estado");
            CollectionAssert.AreEqual(new[] { EstadoConexionTiempoReal.Conectando, EstadoConexionTiempoReal.Conectado }, estados.ToArray());
            avisos.Detener();
        }

        // ---- El token rechazado (401) al conectar ----

        private static async Task<IServicioAutenticacion> ConectarTrasUnFallo(Exception fallo)
        {
            IServicioAutenticacion autenticacion = AutenticacionCon("t1", "t2");
            var segunda = new ConexionFalsa();
            int intentos = 0;
            var avisos = new AvisosEnTiempoRealSignalR("http://api/signalr", autenticacion,
                (url, token) =>
                {
                    ConexionFalsa conexion = Interlocked.Increment(ref intentos) == 1 ? new ConexionFalsa { FalloAlIniciar = fallo } : segunda;
                    conexion.Token = token;
                    return conexion;
                },
                (espera, ct) => espera == AvisosEnTiempoRealSignalR.INTERVALO_REVISION_TOKEN ? EsperaInfinita(ct) : Task.CompletedTask, null);

            avisos.Iniciar();
            await segunda.Iniciada.Task.WaitAsync(TIMEOUT);
            avisos.Detener();
            Assert.AreEqual("t2", segunda.Token);
            return autenticacion;
        }

        [TestMethod]
        public async Task AlConectar_Un401_PideOtroTokenAntesDeReintentar()
        {
            var rechazado = new Microsoft.AspNet.SignalR.Client.HttpClientException(new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.Unauthorized));

            IServicioAutenticacion autenticacion = await ConectarTrasUnFallo(new AggregateException(new InvalidOperationException("al conectar", rechazado)));

            A.CallTo(() => autenticacion.RenovarTokenAsync("t1")).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task AlConectar_OtroFallo_NoTocaElToken()
        {
            var caida = new Microsoft.AspNet.SignalR.Client.HttpClientException(new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.ServiceUnavailable));

            IServicioAutenticacion autenticacion = await ConectarTrasUnFallo(caida);

            A.CallTo(() => autenticacion.RenovarTokenAsync(A<string>._)).MustNotHaveHappened();
        }

        // ---- Nesto#630 (NestoAPI#834): la versión de Nesto en la cadena de conexión ----

        [TestMethod]
        public void ParametrosConexion_ConVersion_LlevaLaVersionDelProveedorYElToken()
        {
            Dictionary<string, string> parametros = ConexionAvisosSignalR.ParametrosConexion("jwt-1", () => "1.10.56.0");

            Assert.AreEqual("jwt-1", parametros["access_token"]);
            Assert.AreEqual("1.10.56.0", parametros[ConexionAvisosSignalR.PARAMETRO_VERSION]);
            Assert.AreEqual("version", ConexionAvisosSignalR.PARAMETRO_VERSION);
            Assert.AreEqual(2, parametros.Count);
        }

        [TestMethod]
        public void ParametrosConexion_SinVersionConocida_NoMandaLaClave()
        {
            foreach (Func<string> proveedor in new Func<string>[] { () => null, () => "", () => "   ", null })
            {
                Dictionary<string, string> parametros = ConexionAvisosSignalR.ParametrosConexion("jwt-1", proveedor);

                Assert.IsFalse(parametros.ContainsKey(ConexionAvisosSignalR.PARAMETRO_VERSION));
                Assert.AreEqual("jwt-1", parametros["access_token"]);
                Assert.AreEqual(1, parametros.Count);
            }
        }
    }
}

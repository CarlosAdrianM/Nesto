using ControlesUsuario.Services;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.Cliente;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace ClienteTests
{
    /// <summary>
    /// NestoAPI#918 corte 3: la pantalla «Club Oro y Platino» (propuestas por aprobar, miembros y excepciones) y su servicio de api/Club.
    /// </summary>
    [TestClass]
    public class ClubOroPlatinoTests
    {
        private IServicioClubOroPlatino servicio;
        private IServicioDialogos dialogos;
        private readonly List<string> errores = new();
        private readonly List<string> confirmaciones = new();

        [TestInitialize]
        public void Preparar()
        {
            servicio = A.Fake<IServicioClubOroPlatino>();
            dialogos = A.Fake<IServicioDialogos>();
            A.CallTo(() => dialogos.ShowError(A<string>._)).Invokes((string m) => errores.Add(m));
            A.CallTo(() => dialogos.ShowConfirmationAnswer(A<string>._, A<string>._, A<bool>._))
                .Invokes((string _, string m, bool __) => confirmaciones.Add(m)).Returns(true);
            A.CallTo(() => servicio.LeerPropuestas(A<string>._)).Returns(new ListadoPropuestasClubModel { FotoFecha = new DateTime(2026, 12, 13) });
            A.CallTo(() => servicio.LeerMiembros(A<string>._)).Returns(new ListadoMiembrosClubModel { Vigente = true });
        }

        private static PropuestaClubModel Propuesta(int id, string cliente, string nombre, string vendedor, string aprobador, string tipo, string actual, string propuesto, decimal compras = 5230m)
            => new PropuestaClubModel
            {
                Id = id, Cliente = cliente, Nombre = nombre, Vendedor = vendedor, Aprobador = aprobador, Tipo = tipo,
                Causa = "Compras", NivelActual = actual, NivelPropuesto = propuesto, Compras12Meses = compras, Minimo = 5000m,
                Texto = $"Texto de la propuesta {id}.", Estado = "Pendiente"
            };

        private void ConPropuestas(params PropuestaClubModel[] propuestas)
            => A.CallTo(() => servicio.LeerPropuestas(A<string>._)).Returns(new ListadoPropuestasClubModel { FotoFecha = new DateTime(2026, 12, 13), Pendientes = propuestas.ToList() });

        private static PropuestaClubModel[] Tres() => new[]
        {
            Propuesta(15, "15191", "PELUQUERÍA PRUEBA", "JGP", "Calle", "Alta", null, "Platino"),
            Propuesta(16, "20001", "ESTÉTICA LUNA", "ASH", "Telefono", "Alta", null, "Oro", 2100m),
            Propuesta(17, "30002", "CENTRO SOL", "JGP", "Calle", "Salida", "Oro", null, 300m)
        };

        private async Task<ClubOroPlatinoViewModel> Cargado()
        {
            var vm = new ClubOroPlatinoViewModel(servicio, dialogos);
            await vm.CargarAsync();
            return vm;
        }

        // ---------------- Carga y avisos ----------------

        [TestMethod]
        public async Task Carga_TraeLasPropuestasYLosMiembros_YLosVendedoresParaElFiltro()
        {
            ConPropuestas(Tres());
            A.CallTo(() => servicio.LeerMiembros("1")).Returns(new ListadoMiembrosClubModel
            {
                Vigente = true,
                Miembros = new List<MiembroClubModel> { new MiembroClubModel { Cliente = "40000", Nombre = "SALÓN MAR", Vendedor = "DLP", Nivel = "Oro", Aprobador = "Calle" } }
            });

            var vm = await Cargado();

            Assert.AreEqual(3, vm.PropuestasVisibles.Count);
            Assert.AreEqual(1, vm.MiembrosVisibles.Count);
            CollectionAssert.AreEqual(new[] { "Todos", "ASH", "DLP", "JGP" }, vm.OpcionesVendedor.ToList());
            Assert.AreEqual("Cifras del cálculo del 13/12/2026", vm.TextoFoto);
            Assert.IsFalse(vm.HayAvisoClub);
            Assert.IsNull(vm.TextoSinPropuestas);
            Assert.AreEqual("3 propuestas pendientes", vm.ResumenPropuestas);
            Assert.AreEqual("Entrada", vm.PropuestasVisibles[0].Tipo);
            Assert.AreEqual("Teléfono", vm.PropuestasVisibles[1].Equipo);
        }

        [TestMethod]
        public async Task SinPropuestas_LoDiceEnVezDeQuedarseVacia()
        {
            var vm = await Cargado();

            Assert.AreEqual(ReglasPantallaClub.SIN_PROPUESTAS, vm.TextoSinPropuestas);
            Assert.IsTrue(vm.HayTextoSinPropuestas);
            Assert.AreEqual(ReglasPantallaClub.SIN_MIEMBROS, vm.TextoSinMiembros);
            Assert.IsFalse(vm.AprobarCommand.CanExecute(null));
        }

        [TestMethod]
        public async Task ClubApagado_DiceQueTodaviaNoEstaActivado()
        {
            A.CallTo(() => servicio.LeerMiembros(A<string>._)).Returns(new ListadoMiembrosClubModel
            {
                Vigente = false,
                MotivoNoVigente = "El club Oro y Platino está apagado (ParametrosUsuario «(defecto)» Club.Activo distinto de «1»)."
            });

            var vm = await Cargado();

            Assert.AreEqual(ReglasPantallaClub.MENSAJE_APAGADO, vm.AvisoClub);
            Assert.IsTrue(vm.HayAvisoClub);
        }

        [TestMethod]
        public async Task ClubAntesDeLaFecha_DiceCuandoEntraEnVigor()
        {
            A.CallTo(() => servicio.LeerMiembros(A<string>._)).Returns(new ListadoMiembrosClubModel
            {
                Vigente = false,
                MotivoNoVigente = "El club Oro y Platino entra en vigor el 01/01/2027."
            });

            var vm = await Cargado();

            StringAssert.StartsWith(vm.AvisoClub, "El club Oro y Platino entra en vigor el 01/01/2027.");
        }

        [TestMethod]
        public async Task SinTablas_SoloDiceQueNoEstaPreparado()
        {
            A.CallTo(() => servicio.LeerPropuestas(A<string>._)).Returns(new ListadoPropuestasClubModel { Aviso = "Faltan las tablas del club (Scripts/Issue918_ClubOroPlatino.sql)." });
            A.CallTo(() => servicio.LeerMiembros(A<string>._)).Returns(new ListadoMiembrosClubModel
            {
                Vigente = false,
                MotivoNoVigente = "El club Oro y Platino está apagado (ParametrosUsuario «(defecto)» Club.Activo distinto de «1»).",
                Aviso = "Faltan las tablas del club (Scripts/Issue918_ClubOroPlatino.sql)."
            });

            var vm = await Cargado();

            Assert.AreEqual(ReglasPantallaClub.MENSAJE_SIN_TABLAS, vm.AvisoClub);
            Assert.AreEqual(ReglasPantallaClub.SIN_PROPUESTAS, vm.TextoSinPropuestas);
        }

        [TestMethod]
        public async Task SinNingunCalculo_LoDice()
        {
            A.CallTo(() => servicio.LeerPropuestas(A<string>._)).Returns(new ListadoPropuestasClubModel { Aviso = "Todavía no hay ningún cálculo del club: lance POST api/Club/Foto/Calcular." });

            var vm = await Cargado();

            Assert.AreEqual(ReglasPantallaClub.MENSAJE_SIN_FOTO, vm.AvisoClub);
        }

        [TestMethod]
        public async Task LeerFallaCon403_SeEnsenaElTextoDeLaApi()
        {
            A.CallTo(() => servicio.LeerPropuestas(A<string>._)).ThrowsAsync(new ApiRepartoException("No tiene permiso para ver el club Oro y Platino de ese vendedor.", 403, null, false));
            A.CallTo(() => servicio.LeerMiembros(A<string>._)).ThrowsAsync(new ApiRepartoException("No tiene permiso para ver el club Oro y Platino de ese vendedor.", 403, null, false));

            var vm = await Cargado();

            Assert.AreEqual("No tiene permiso para ver el club Oro y Platino de ese vendedor.", vm.Mensaje, "El mismo texto no se repite");
            Assert.IsNull(vm.TextoSinPropuestas, "Sin leer no se dice «no hay propuestas»");
        }

        // ---------------- Filtros ----------------

        [TestMethod]
        public async Task Filtros_PorNivelEquipoVendedorYBusqueda()
        {
            ConPropuestas(Tres());
            var vm = await Cargado();

            vm.NivelFiltro = "Oro";
            CollectionAssert.AreEqual(new[] { 16, 17 }, vm.PropuestasVisibles.Select(p => p.Id).ToList(), "Oro: la que entra en Oro y la que sale de Oro");

            vm.NivelFiltro = "Todos";
            vm.EquipoFiltro = "Teléfono";
            CollectionAssert.AreEqual(new[] { 16 }, vm.PropuestasVisibles.Select(p => p.Id).ToList());

            vm.EquipoFiltro = "Todos";
            vm.VendedorFiltro = "JGP";
            CollectionAssert.AreEqual(new[] { 15, 17 }, vm.PropuestasVisibles.Select(p => p.Id).ToList());

            vm.VendedorFiltro = "Todos";
            vm.Busqueda = "luna";
            CollectionAssert.AreEqual(new[] { 16 }, vm.PropuestasVisibles.Select(p => p.Id).ToList());

            vm.Busqueda = "3000";
            CollectionAssert.AreEqual(new[] { 17 }, vm.PropuestasVisibles.Select(p => p.Id).ToList(), "El principio del número");

            vm.Busqueda = "nadie";
            Assert.AreEqual(ReglasPantallaClub.SIN_PROPUESTAS_FILTRO, vm.TextoSinPropuestas);
            Assert.AreEqual("0 propuestas pendientes (de 3)", vm.ResumenPropuestas);
        }

        [TestMethod]
        public async Task Filtros_TambienParaLosMiembros()
        {
            A.CallTo(() => servicio.LeerMiembros(A<string>._)).Returns(new ListadoMiembrosClubModel
            {
                Vigente = true,
                Miembros = new List<MiembroClubModel>
                {
                    new MiembroClubModel { Cliente = "1", Nombre = "A", Vendedor = "JGP", Nivel = "Oro", Aprobador = "Calle" },
                    new MiembroClubModel { Cliente = "2", Nombre = "B", Vendedor = "ASH", Nivel = "Platino", Aprobador = "Telefono", Suspendido = true }
                }
            });
            var vm = await Cargado();

            vm.NivelFiltro = "Platino";

            Assert.AreEqual("2", vm.MiembrosVisibles.Single().Cliente);
            Assert.AreEqual("Suspendida", vm.MiembrosVisibles.Single().TextoSuspendido);
            Assert.AreEqual("Platino: 1 · Oro: 0 · suspendidas: 1", vm.ResumenMiembros);
        }

        [TestMethod]
        public async Task Filtrar_DesmarcaLasQueDejanDeVerse_YNuncaSeApruebaLoQueNoSeVe()
        {
            ConPropuestas(Tres());
            var vm = await Cargado();
            vm.MarcarVisiblesCommand.Execute(null);
            Assert.AreEqual(3, vm.Objetivo().Count);

            vm.EquipoFiltro = "Calle";

            Assert.IsFalse(vm.PropuestasVisibles.Any(p => p.Id == 16));
            CollectionAssert.AreEqual(new[] { 15, 17 }, vm.Objetivo().Select(p => p.Id).ToList());
            vm.EquipoFiltro = "Todos";
            Assert.AreEqual(2, vm.Objetivo().Count, "La 16 sigue desmarcada al volver a verse");
        }

        // ---------------- Aprobar y rechazar ----------------

        [TestMethod]
        public async Task AprobarUna_ConfirmaLlamaYVuelveALeer()
        {
            ConPropuestas(Tres());
            var vm = await Cargado();
            vm.Seleccionada = vm.PropuestasVisibles[0];
            Assert.AreEqual("Aprobar", vm.TextoAprobar);

            await vm.AprobarCommand.ExecuteAsync(null);

            StringAssert.Contains(confirmaciones.Single(), "Va a aprobar esta propuesta:");
            StringAssert.Contains(confirmaciones.Single(), "15191 PELUQUERÍA PRUEBA: Texto de la propuesta 15.");
            A.CallTo(() => servicio.Aprobar(15)).MustHaveHappenedOnceExactly();
            A.CallTo(() => servicio.LeerPropuestas(A<string>._)).MustHaveHappenedTwiceExactly();
            Assert.AreEqual("Propuesta aprobada.", vm.Mensaje);
            Assert.AreEqual(0, errores.Count);
        }

        [TestMethod]
        public async Task AprobarSinConfirmar_NoHaceNada()
        {
            ConPropuestas(Tres());
            A.CallTo(() => dialogos.ShowConfirmationAnswer(A<string>._, A<string>._, A<bool>._)).Returns(false);
            var vm = await Cargado();
            vm.Seleccionada = vm.PropuestasVisibles[0];

            await vm.AprobarCommand.ExecuteAsync(null);

            A.CallTo(() => servicio.Aprobar(A<int>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task AprobarVariasMarcadas_UnaLlamadaPorPropuesta()
        {
            ConPropuestas(Tres());
            var vm = await Cargado();
            vm.PropuestasVisibles[0].Marcada = true;
            vm.PropuestasVisibles[2].Marcada = true;
            vm.Seleccionada = vm.PropuestasVisibles[1]; // con marcadas, la elegida no cuenta
            Assert.AreEqual("Aprobar las marcadas (2)", vm.TextoAprobar);

            await vm.AprobarCommand.ExecuteAsync(null);

            StringAssert.StartsWith(confirmaciones.Single(), "Va a aprobar 2 propuestas:");
            A.CallTo(() => servicio.Aprobar(15)).MustHaveHappenedOnceExactly();
            A.CallTo(() => servicio.Aprobar(17)).MustHaveHappenedOnceExactly();
            A.CallTo(() => servicio.Aprobar(16)).MustNotHaveHappened();
            Assert.AreEqual("2 propuestas aprobadas.", vm.Mensaje);
        }

        [TestMethod]
        public async Task AprobarUnaCon403_SeEnsenaElMensajeDeLaApiTalCual()
        {
            ConPropuestas(Tres());
            A.CallTo(() => servicio.Aprobar(15)).ThrowsAsync(new ApiRepartoException("Solo pueden dar el visto bueno de las clientas de calle: Alberto.", 403, "SIN_PERMISO", false));
            var vm = await Cargado();
            vm.Seleccionada = vm.PropuestasVisibles[0];

            await vm.AprobarCommand.ExecuteAsync(null);

            Assert.AreEqual("Solo pueden dar el visto bueno de las clientas de calle: Alberto.", errores.Single());
            A.CallTo(() => servicio.LeerPropuestas(A<string>._)).MustHaveHappenedTwiceExactly();
        }

        [TestMethod]
        public async Task AprobarVariasConUn409_DiceCuantasSiYElMotivoDeLaQueNo()
        {
            ConPropuestas(Tres());
            A.CallTo(() => servicio.Aprobar(17)).ThrowsAsync(new ApiRepartoException("La propuesta ya está resuelta.", 409, "YA_RESUELTA", false));
            var vm = await Cargado();
            vm.MarcarVisiblesCommand.Execute(null);

            await vm.AprobarCommand.ExecuteAsync(null);

            string error = errores.Single();
            StringAssert.StartsWith(error, "Aprobadas 2 de 3. No se han podido:");
            StringAssert.Contains(error, "30002 CENTRO SOL: La propuesta ya está resuelta.");
        }

        [TestMethod]
        public async Task RechazarVarias_PideUnMotivoYLoMandaEnCadaUna()
        {
            ConPropuestas(Tres());
            A.CallTo(() => dialogos.GetText(A<string>._, A<string>._)).ReturnsNextFromSequence("   ", "No ha comprado este trimestre");
            var vm = await Cargado();
            vm.PropuestasVisibles[0].Marcada = true;
            vm.PropuestasVisibles[1].Marcada = true;

            await vm.RechazarCommand.ExecuteAsync(null);

            Assert.AreEqual(ClubOroPlatinoViewModel.MENSAJE_MOTIVO_VACIO, errores.Single(), "Vacío no vale: lo vuelve a pedir");
            A.CallTo(() => servicio.Rechazar(15, "No ha comprado este trimestre")).MustHaveHappenedOnceExactly();
            A.CallTo(() => servicio.Rechazar(16, "No ha comprado este trimestre")).MustHaveHappenedOnceExactly();
            Assert.AreEqual("2 propuestas rechazadas.", vm.Mensaje);
        }

        [TestMethod]
        public async Task RechazarCancelando_NoHaceNada()
        {
            ConPropuestas(Tres());
            A.CallTo(() => dialogos.GetText(A<string>._, A<string>._)).Returns((string)null);
            var vm = await Cargado();
            vm.Seleccionada = vm.PropuestasVisibles[0];

            await vm.RechazarCommand.ExecuteAsync(null);

            A.CallTo(() => servicio.Rechazar(A<int>._, A<string>._)).MustNotHaveHappened();
        }

        // ---------------- Excepción a mano ----------------

        [TestMethod]
        public async Task Excepcion_SoloSeHaceTrasUnEnsayoBuenoDeLosMismosDatos()
        {
            A.CallTo(() => servicio.Excepcion("1", "15191", "Oro", "Clienta histórica", true))
                .Returns(new ResultadoCambioClubModel { Ensayo = true, Mensaje = "Ensayo: se podría hacer, pero no se ha guardado nada. 15191 pasa a Oro como excepción." });
            var vm = await Cargado();
            vm.ExcepcionCliente = "15191";
            vm.ExcepcionNivel = "Oro";
            vm.ExcepcionMotivo = "Clienta histórica";
            Assert.IsFalse(vm.HacerExcepcionCommand.CanExecute(null));

            await vm.ComprobarExcepcionCommand.ExecuteAsync(null);
            Assert.IsTrue(vm.HacerExcepcionCommand.CanExecute(null));
            StringAssert.StartsWith(vm.ResultadoExcepcion, "Ensayo:");

            vm.ExcepcionMotivo = "Otro motivo";
            Assert.IsFalse(vm.HacerExcepcionCommand.CanExecute(null), "Cambiar algo pide comprobar otra vez");
            vm.ExcepcionMotivo = "Clienta histórica";
            Assert.IsTrue(vm.HacerExcepcionCommand.CanExecute(null));

            await vm.HacerExcepcionCommand.ExecuteAsync(null);

            A.CallTo(() => servicio.Excepcion("1", "15191", "Oro", "Clienta histórica", false)).MustHaveHappenedOnceExactly();
            StringAssert.Contains(confirmaciones.Single(), "15191");
            Assert.IsFalse(vm.HacerExcepcionCommand.CanExecute(null));
        }

        [TestMethod]
        public async Task Excepcion_Con409DelTope_SeEnsenaElTextoYNoDejaHacerla()
        {
            A.CallTo(() => servicio.Excepcion(A<string>._, A<string>._, A<string>._, A<string>._, true))
                .ThrowsAsync(new ApiRepartoException("No se puede: el nivel Oro tendría 3 excepciones entre 21 miembros y el tope es el 10 % (2).", 409, "TOPE_EXCEPCIONES", false));
            var vm = await Cargado();
            vm.ExcepcionCliente = "15191";
            vm.ExcepcionMotivo = "Clienta histórica";

            await vm.ComprobarExcepcionCommand.ExecuteAsync(null);

            Assert.AreEqual("No se puede: el nivel Oro tendría 3 excepciones entre 21 miembros y el tope es el 10 % (2).", vm.ResultadoExcepcion);
            Assert.IsTrue(vm.ResultadoExcepcionEsError);
            Assert.IsFalse(vm.HacerExcepcionCommand.CanExecute(null));
        }

        // ---------------- Reglas puras ----------------

        [TestMethod]
        public void TextoTipo_EntradaYCausaImpagados()
        {
            Assert.AreEqual("Entrada", ReglasPantallaClub.TextoTipo("Alta", "Compras"));
            Assert.AreEqual("Salida por impagados", ReglasPantallaClub.TextoTipo("Salida", "Impagados"));
            Assert.AreEqual("Bajada", ReglasPantallaClub.TextoTipo("Bajada", "Compras"));
        }

        [TestMethod]
        public void TextoResultado_NingunaHecha()
        {
            Assert.AreEqual("No se ha podido hacer ninguna de las 2:\r\n• a\r\n• b", ReglasPantallaClub.TextoResultado("rechazada", 0, new[] { "a", "b" }));
        }

        // ---------------- Servicio ----------------

        private sealed class Grabador : HttpMessageHandler
        {
            private readonly HttpStatusCode _codigo;
            private readonly string _cuerpo;
            public List<(HttpMethod Metodo, string Url, string Cuerpo)> Peticiones { get; } = new();

            public Grabador(HttpStatusCode codigo, string cuerpo)
            {
                _codigo = codigo;
                _cuerpo = cuerpo;
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                string cuerpo = request.Content == null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
                Peticiones.Add((request.Method, request.RequestUri.ToString(), cuerpo));
                return new HttpResponseMessage(_codigo) { Content = new StringContent(_cuerpo ?? string.Empty) };
            }
        }

        private static (ServicioClubOroPlatino Servicio, Grabador Grabador) Servicio(HttpStatusCode codigo, string cuerpo)
        {
            var grabador = new Grabador(codigo, cuerpo);
            IClienteApiFactory fabrica = A.Fake<IClienteApiFactory>();
            A.CallTo(() => fabrica.Crear()).ReturnsLazily(() => new HttpClient(grabador) { BaseAddress = new Uri("https://api.nuevavision.es/api/") });
            return (new ServicioClubOroPlatino(fabrica), grabador);
        }

        [TestMethod]
        public async Task Servicio_LeerPropuestas_RutaYContenido()
        {
            var (s, g) = Servicio(HttpStatusCode.OK, "{\"Empresa\":\"1\",\"FotoFecha\":\"2026-12-13T21:05:00\",\"Pendientes\":[{\"Id\":15,\"Cliente\":\"15191\",\"Tipo\":\"Alta\",\"NivelPropuesto\":\"Platino\",\"Compras12Meses\":5230.5,\"Aprobador\":\"Calle\",\"Texto\":\"Entrar en Platino\"}],\"Candidatas\":[],\"CercaDeOro\":[],\"Aviso\":null}");

            ListadoPropuestasClubModel listado = await s.LeerPropuestas("1");

            Assert.AreEqual("https://api.nuevavision.es/api/Club/Propuestas?empresa=1", g.Peticiones.Single().Url);
            Assert.AreEqual(HttpMethod.Get, g.Peticiones.Single().Metodo);
            Assert.AreEqual(15, listado.Pendientes.Single().Id);
            Assert.AreEqual(5230.5m, listado.Pendientes.Single().Compras12Meses);
        }

        [TestMethod]
        public async Task Servicio_LeerMiembros_Ruta()
        {
            var (s, g) = Servicio(HttpStatusCode.OK, "{\"Vigente\":false,\"MotivoNoVigente\":\"apagado\",\"Miembros\":[]}");

            ListadoMiembrosClubModel listado = await s.LeerMiembros(null);

            Assert.AreEqual("https://api.nuevavision.es/api/Club/Miembros?empresa=1", g.Peticiones.Single().Url);
            Assert.IsFalse(listado.Vigente);
        }

        [TestMethod]
        public async Task Servicio_AprobarYRechazar_SinEnsayoYConElMotivo()
        {
            var (s, g) = Servicio(HttpStatusCode.OK, "{\"Hecho\":true,\"Mensaje\":\"Hecho\"}");

            ResultadoCambioClubModel r = await s.Aprobar(15);
            await s.Rechazar(16, " No llega ");

            Assert.IsTrue(r.Hecho);
            Assert.AreEqual(HttpMethod.Post, g.Peticiones[0].Metodo);
            Assert.AreEqual("https://api.nuevavision.es/api/Club/Propuestas/15/Aprobar?ensayo=false", g.Peticiones[0].Url);
            Assert.AreEqual("https://api.nuevavision.es/api/Club/Propuestas/16/Rechazar?ensayo=false", g.Peticiones[1].Url);
            Assert.AreEqual("No llega", (string)JObject.Parse(g.Peticiones[1].Cuerpo)["Motivo"]);
        }

        [TestMethod]
        public async Task Servicio_Excepcion_ConEnsayoYSusDatos()
        {
            var (s, g) = Servicio(HttpStatusCode.OK, "{\"Ensayo\":true,\"Mensaje\":\"Ensayo: se podría hacer\"}");

            await s.Excepcion("1", " 15191 ", "Oro", "Motivo", true);

            Assert.AreEqual("https://api.nuevavision.es/api/Club/Excepciones?ensayo=true", g.Peticiones.Single().Url);
            JObject cuerpo = JObject.Parse(g.Peticiones.Single().Cuerpo);
            Assert.AreEqual("15191", (string)cuerpo["Cliente"]);
            Assert.AreEqual("Oro", (string)cuerpo["Nivel"]);
            Assert.AreEqual("1", (string)cuerpo["Empresa"]);
        }

        [TestMethod]
        public async Task Servicio_409ConMensajeYCodigo_SeLanzaConElTextoDeLaApi()
        {
            var (s, _) = Servicio(HttpStatusCode.Conflict, "{\"Ensayo\":false,\"Hecho\":false,\"Codigo\":\"TOPE_EXCEPCIONES\",\"Mensaje\":\"No se puede: el tope es el 10 % (2).\"}");

            var ex = await Assert.ThrowsExceptionAsync<ApiRepartoException>(() => s.Aprobar(15));

            Assert.AreEqual("No se puede: el tope es el 10 % (2).", ex.Message);
            Assert.AreEqual(409, ex.CodigoHttp);
            Assert.AreEqual("TOPE_EXCEPCIONES", ex.CodigoApi);
        }

        [TestMethod]
        public async Task Servicio_403ComoCadena_SeLanzaConEseTexto()
        {
            var (s, _) = Servicio(HttpStatusCode.Forbidden, "\"No tiene permiso para ver el club Oro y Platino de ese vendedor.\"");

            var ex = await Assert.ThrowsExceptionAsync<ApiRepartoException>(() => s.LeerPropuestas("1"));

            Assert.AreEqual("No tiene permiso para ver el club Oro y Platino de ese vendedor.", ex.Message);
            Assert.AreEqual(403, ex.CodigoHttp);
        }

        [TestMethod]
        public async Task Servicio_ServidorSinElClub_LoDice()
        {
            var (s, _) = Servicio(HttpStatusCode.NotFound, "{\"Message\":\"No HTTP resource was found that matches the request URI\"}");

            var ex = await Assert.ThrowsExceptionAsync<ApiRepartoException>(() => s.LeerMiembros("1"));

            Assert.AreEqual(ErroresApiReparto.MENSAJE_SERVIDOR_SIN_ACTUALIZAR, ex.Message);
        }
        // ----- Sugerencia 1765 (Sancho): a quién se le enseña la pantalla del club en el menú -----

        [TestMethod]
        public void PermisoClub_SeEnsena_LoQueDigaLaApi_YConUnaApiAnteriorSoloQuienApruebaYDireccionEInformatica()
        {
            Assert.IsFalse(new PermisoClubModel { PuedeVerPantalla = false, EsDireccionOInformatica = true }.SeEnsenaLaPantalla, "manda la API");
            Assert.IsTrue(new PermisoClubModel { PuedeVerPantalla = true }.SeEnsenaLaPantalla, "en vigor: a todos");
            Assert.IsFalse(new PermisoClubModel().SeEnsenaLaPantalla, "API anterior y un vendedor");
            Assert.IsTrue(new PermisoClubModel { PuedeAprobar = true }.SeEnsenaLaPantalla, "API anterior y quien aprueba");
            Assert.IsTrue(new PermisoClubModel { EsDireccionOInformatica = true }.SeEnsenaLaPantalla, "API anterior y Dirección");
            Assert.AreEqual("Club/PuedeAprobar?empresa=1", ServicioClubOroPlatino.RutaPermiso(null));
        }

        private CrearClienteViewModel MenuDeClientes(IServicioClubOroPlatino servicioClub)
            => new CrearClienteViewModel(A.Fake<IServicioNavegacion>(), A.Fake<IConfiguracion>(), A.Fake<IClienteService>(),
                new CommunityToolkit.Mvvm.Messaging.WeakReferenceMessenger(), dialogos, servicioClub: servicioClub);

        [TestMethod]
        public async Task MenuDeClientes_ElClubNoSeEnsenaHastaQueLaApiDiceQueSi()
        {
            A.CallTo(() => servicio.LeerPermiso(A<string>._)).Returns(new PermisoClubModel { PuedeVerPantalla = true });
            CrearClienteViewModel vm = MenuDeClientes(servicio);

            Assert.IsFalse(vm.PuedeVerClub, "antes de saberlo, oculto");
            Assert.IsFalse(vm.AbrirClubOroPlatinoCommand.CanExecute(null));

            await vm.CargarPermisoClub();

            Assert.IsTrue(vm.PuedeVerClub);
            Assert.IsTrue(vm.AbrirClubOroPlatinoCommand.CanExecute(null));
        }

        [TestMethod]
        public async Task MenuDeClientes_UnVendedorAntesDeEnero_OSiLaApiFalla_NoVeElClub()
        {
            A.CallTo(() => servicio.LeerPermiso(A<string>._)).Returns(new PermisoClubModel { PuedeVerPantalla = false });
            CrearClienteViewModel vendedor = MenuDeClientes(servicio);
            await vendedor.CargarPermisoClub();
            Assert.IsFalse(vendedor.PuedeVerClub);

            var roto = A.Fake<IServicioClubOroPlatino>();
            A.CallTo(() => roto.LeerPermiso(A<string>._)).Throws(new HttpRequestException("sin red"));
            CrearClienteViewModel sinRed = MenuDeClientes(roto);
            await sinRed.CargarPermisoClub();
            Assert.IsFalse(sinRed.PuedeVerClub);

            CrearClienteViewModel sinServicio = MenuDeClientes(null);
            await sinServicio.CargarPermisoClub();
            Assert.IsFalse(sinServicio.PuedeVerClub);
        }
    }
}

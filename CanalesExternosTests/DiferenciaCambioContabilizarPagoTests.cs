using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.Cajas.Interfaces;
using Nesto.Modulos.Cajas.Models;
using Nesto.Modulos.CanalesExternos;
using Nesto.Modulos.CanalesExternos.Interfaces;
using Nesto.Modulos.CanalesExternos.Models;
using Nesto.Modulos.CanalesExternos.Services;
using Nesto.Modulos.CanalesExternos.ViewModels;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace CanalesExternosTests
{
    /// <summary>
    /// Carlos 03/12/26: al contabilizar un pago de Amazon en otra divisa se piden a la API (POST api/Prepagos/CanalExterno/Buscar) los
    /// prepagos en euros de sus pedidos y se ajusta la diferencia de cambio contra 66800001/76800000 con el tope del 3 %. El usuario ve el
    /// ajuste antes de contabilizar; si la API no deja leerlos, se contabiliza como antes y se dice.
    /// </summary>
    [TestClass]
    public class DiferenciaCambioContabilizarPagoTests
    {
        private const string UK = "44000049";
        private const string PEDIDO = "202-7415887-8798760";
        private const string OTRO = "203-5194316-4233959";
        private const string SERVIDOR = "https://api.nuevavision.es/api/";

        // ================================================================== el servicio

        private sealed class ApiDeMentira : HttpMessageHandler
        {
            public List<(Uri Url, string Cuerpo)> Llamadas { get; } = new List<(Uri, string)>();
            public Func<int, string, HttpResponseMessage> Responder { get; set; }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                string cuerpo = request.Content == null ? null : await request.Content.ReadAsStringAsync();
                Llamadas.Add((request.RequestUri, cuerpo));
                return Responder(Llamadas.Count, cuerpo);
            }
        }

        private static HttpResponseMessage Json(HttpStatusCode estado, string json)
            => new HttpResponseMessage(estado) { Content = new StringContent(json) };

        private static (CanalesExternosPagosService Servicio, ApiDeMentira Api) Servicio(Func<int, string, HttpResponseMessage> responder, bool autorizado = true)
        {
            var api = new ApiDeMentira { Responder = responder };
            IConfiguracion configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.servidorAPI).Returns(SERVIDOR);
            IServicioAutenticacion autenticacion = A.Fake<IServicioAutenticacion>();
            A.CallTo(() => autenticacion.ConfigurarAutorizacion(A<HttpClient>._)).Returns(autorizado);
            IClienteApiFactory fabrica = A.Fake<IClienteApiFactory>();
            A.CallTo(() => fabrica.Crear()).ReturnsLazily(() => new HttpClient(api) { BaseAddress = new Uri(SERVIDOR) });
            return (new CanalesExternosPagosService(configuracion, autenticacion, fabrica), api);
        }

        [TestMethod]
        public async Task Servicio_PostConLaEmpresaYLosIdsSinFba_YJuntaLaRespuesta()
        {
            var (servicio, api) = Servicio((_, __) => Json(HttpStatusCode.OK,
                "{\"Prepagos\":[{\"AmazonOrderId\":\"" + PEDIDO + "\",\"Importe\":36.31,\"CuentaContable\":\"" + UK + "\",\"Pedido\":931000,\"NumeroPrepagos\":1}]," +
                "\"NoEncontrados\":[\"" + OTRO + "\"],\"ConVariosPrepagos\":[],\"Desde\":\"2025-12-03T00:00:00\"}"));

            PrepagosAmazonLeidos leidos = await servicio.BuscarPrepagosAmazon(new[] { "FBA " + PEDIDO, PEDIDO, " " + OTRO + " " });

            Assert.IsTrue(leidos.Leidos);
            Assert.AreEqual(1, api.Llamadas.Count);
            Assert.AreEqual(SERVIDOR + "Prepagos/CanalExterno/Buscar", api.Llamadas[0].Url.ToString());
            JObject cuerpo = JObject.Parse(api.Llamadas[0].Cuerpo);
            Assert.AreEqual("1", (string)cuerpo["Empresa"]);
            CollectionAssert.AreEqual(new[] { PEDIDO, OTRO }, cuerpo["AmazonOrderIds"].Select(t => (string)t).ToArray());
            Assert.AreEqual(36.31M, leidos.Prepagos[PEDIDO].Importe);
            CollectionAssert.AreEqual(new[] { OTRO }, leidos.NoEncontrados);
        }

        [TestMethod]
        public async Task Servicio_MasDe500Ids_SeTrocea()
        {
            List<string> ids = Enumerable.Range(0, 501).Select(i => $"402-{i:0000000}-1234567").ToList();
            var (servicio, api) = Servicio((_, __) => Json(HttpStatusCode.OK, "{\"Prepagos\":[],\"NoEncontrados\":[],\"ConVariosPrepagos\":[]}"));

            PrepagosAmazonLeidos leidos = await servicio.BuscarPrepagosAmazon(ids);

            Assert.IsTrue(leidos.Leidos);
            Assert.AreEqual(2, api.Llamadas.Count);
            Assert.AreEqual(500, JObject.Parse(api.Llamadas[0].Cuerpo)["AmazonOrderIds"].Count());
            Assert.AreEqual(1, JObject.Parse(api.Llamadas[1].Cuerpo)["AmazonOrderIds"].Count());
        }

        [TestMethod]
        public async Task Servicio_ApiSinElEndpoint404_NoLeidosConElMotivo()
        {
            var (servicio, _) = Servicio((_, __) => Json(HttpStatusCode.NotFound, "{\"Message\":\"No HTTP resource was found\"}"));

            PrepagosAmazonLeidos leidos = await servicio.BuscarPrepagosAmazon(new[] { PEDIDO });

            Assert.IsFalse(leidos.Leidos);
            StringAssert.Contains(leidos.Motivo, "todavía no tiene");
        }

        [TestMethod]
        public async Task Servicio_SinPermiso403_ElTextoDeLaApi()
        {
            var (servicio, _) = Servicio((_, __) => Json(HttpStatusCode.Forbidden, "{\"Message\":\"No tiene permiso para ver los prepagos.\"}"));

            PrepagosAmazonLeidos leidos = await servicio.BuscarPrepagosAmazon(new[] { PEDIDO });

            Assert.IsFalse(leidos.Leidos);
            StringAssert.Contains(leidos.Motivo, "No tiene permiso para ver los prepagos.");
        }

        [TestMethod]
        public async Task Servicio_FallaUnTrozo_NadaLeido()
        {
            List<string> ids = Enumerable.Range(0, 600).Select(i => $"402-{i:0000000}-1234567").ToList();
            var (servicio, _) = Servicio((n, __) => n == 1
                ? Json(HttpStatusCode.OK, "{\"Prepagos\":[],\"NoEncontrados\":[],\"ConVariosPrepagos\":[]}")
                : Json(HttpStatusCode.InternalServerError, "{\"Message\":\"Error\"}"));

            PrepagosAmazonLeidos leidos = await servicio.BuscarPrepagosAmazon(ids);

            Assert.IsFalse(leidos.Leidos, "si un trozo falla no se ajusta media liquidación");
            StringAssert.Contains(leidos.Motivo, "500");
        }

        [TestMethod]
        public async Task Servicio_ErrorDeRed_NoLanza()
        {
            var (servicio, _) = Servicio((_, __) => throw new HttpRequestException("sin red"));

            PrepagosAmazonLeidos leidos = await servicio.BuscarPrepagosAmazon(new[] { PEDIDO });

            Assert.IsFalse(leidos.Leidos);
            StringAssert.Contains(leidos.Motivo, "sin red");
        }

        [TestMethod]
        public async Task Servicio_SinIds_NoLlama()
        {
            var (servicio, api) = Servicio((_, __) => Json(HttpStatusCode.OK, "{}"));

            PrepagosAmazonLeidos leidos = await servicio.BuscarPrepagosAmazon(new[] { "", null });

            Assert.IsTrue(leidos.Leidos);
            Assert.AreEqual(0, api.Llamadas.Count);
        }

        // ================================================================== la regla: qué prepagos se usan y el texto

        private static DetallePagoCanalExterno Detalle(string orderId, decimal importe, string cuenta = UK)
            => new DetallePagoCanalExterno { ExternalId = orderId, CuentaContablePago = cuenta, Importe = importe };

        private static PrepagosAmazonLeidos Leidos(params PrepagoCanalExternoModel[] prepagos)
        {
            var leidos = new PrepagosAmazonLeidos { Leidos = true };
            foreach (PrepagoCanalExternoModel p in prepagos)
            {
                leidos.Prepagos[p.AmazonOrderId] = p;
            }
            return leidos;
        }

        private static PrepagoCanalExternoModel Prepago(string id, decimal importe, int numero = 1, string cuenta = UK)
            => new PrepagoCanalExternoModel { AmazonOrderId = id, Importe = importe, NumeroPrepagos = numero, CuentaContable = cuenta };

        [TestMethod]
        public void Ajustables_ConVariosPrepagosOEnOtraCuenta_FueraConSuAvisoYSinRepetirlo()
        {
            var detalles = new[] { Detalle(PEDIDO, 35.99M), Detalle(OTRO, 19.80M) };
            PrepagosAmazonLeidos leidos = Leidos(Prepago(PEDIDO, 36.31M, numero: 2), Prepago(OTRO, 19.76M, cuenta: "44000047"));
            leidos.ConVariosPrepagos.Add(PEDIDO);
            var avisos = new List<string>();

            IReadOnlyDictionary<string, decimal> prepagos = ReglaDiferenciaCambioAmazon.PrepagosAjustables(leidos, detalles, avisos, out HashSet<string> excluidos);
            ReglaDiferenciaCambioAmazon.Resultado r = ReglaDiferenciaCambioAmazon.Calcular("GBP", detalles, prepagos, excluidos);

            Assert.AreEqual(0, prepagos.Count);
            Assert.AreEqual(0, r.Ajustes.Count);
            Assert.AreEqual(2, avisos.Count);
            StringAssert.Contains(avisos[0], "prepagos apuntados");
            StringAssert.Contains(avisos[1], "44000047");
            Assert.AreEqual(0, r.Avisos.Count, "Calcular no repite el aviso de los excluidos");
        }

        [TestMethod]
        public void Ajustables_SinLeer_Null()
        {
            Assert.IsNull(ReglaDiferenciaCambioAmazon.PrepagosAjustables(PrepagosAmazonLeidos.NoLeidos("x"), new DetallePagoCanalExterno[0], new List<string>(), out _));
        }

        [TestMethod]
        public void TextoConfirmacion_CuantosPedidosYLosTotales()
        {
            var detalles = new[] { Detalle(PEDIDO, 35.99M), Detalle(OTRO, 19.80M) };
            ReglaDiferenciaCambioAmazon.Resultado r = ReglaDiferenciaCambioAmazon.Calcular("GBP", detalles,
                new Dictionary<string, decimal> { { PEDIDO, 36.31M }, { OTRO, 19.76M } });

            string texto = ReglaDiferenciaCambioAmazon.TextoConfirmacion("GBP", r, null);

            StringAssert.Contains(texto, "se ajustan 2 pedidos");
            StringAssert.Contains(texto, "Diferencias negativas: 0,32 € al debe de 66800001 (1 pedido)");
            StringAssert.Contains(texto, "Diferencias positivas: 0,04 € al haber de 76800000 (1 pedido)");
        }

        [TestMethod]
        public void TextoConfirmacion_EnEuros_Nada_YSinLeer_ElMotivo()
        {
            Assert.IsNull(ReglaDiferenciaCambioAmazon.TextoConfirmacion("EUR", null, null));
            StringAssert.Contains(ReglaDiferenciaCambioAmazon.TextoConfirmacion("GBP", null, "su usuario no puede leer los prepagos."),
                "NO se ajusta ninguna, porque su usuario no puede leer los prepagos.");
        }

        [TestMethod]
        public void TextoConfirmacion_MuchosAvisos_SeCortan()
        {
            var r = new ReglaDiferenciaCambioAmazon.Resultado();
            r.Avisos.AddRange(Enumerable.Range(1, 20).Select(i => $"aviso {i}"));

            string texto = ReglaDiferenciaCambioAmazon.TextoConfirmacion("GBP", r, null);

            StringAssert.Contains(texto, "Avisos (20;");
            StringAssert.Contains(texto, "aviso 15");
            Assert.IsFalse(texto.Contains("aviso 16"));
            StringAssert.Contains(texto, "y 5 más");
        }

        // ================================================================== el ViewModel

        private ICanalesExternosPagosService _servicio;
        private IContabilidadService _contabilidad;
        private IServicioDialogos _dialogos;
        private List<PreContabilidadDTO> _contabilizados;
        private string _pregunta;
        private string _notificacion;

        private CanalesExternosPagosViewModel ViewModel(bool contesta = true)
        {
            _servicio = A.Fake<ICanalesExternosPagosService>();
            _contabilidad = A.Fake<IContabilidadService>();
            _dialogos = A.Fake<IServicioDialogos>();
            _contabilizados = null;
            A.CallTo(() => _contabilidad.Contabilizar(A<List<PreContabilidadDTO>>._))
                .Invokes((List<PreContabilidadDTO> l) => _contabilizados = l).Returns(Task.FromResult(1));
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._))
                .Invokes((string _, string texto) => _pregunta = texto).Returns(contesta);
            A.CallTo(() => _dialogos.ShowNotification(A<string>._, A<string>._))
                .Invokes((string _, string texto) => _notificacion = texto);
            return new CanalesExternosPagosViewModel(_dialogos, _servicio, _contabilidad) { RecargarPagosTrasContabilizar = () => { } };
        }

        private static PagoCanalExterno PagoGbp(params DetallePagoCanalExterno[] detalles) => new PagoCanalExterno
        {
            PagoExternalId = "TEST_GBP_12345678901",
            MonedaOriginal = "GBP",
            Importe = detalles.Sum(d => d.Importe),
            ImporteRecibidoBanco = detalles.Sum(d => d.Importe),
            FechaPago = new DateTime(2026, 12, 3),
            DetallesPago = new ObservableCollection<DetallePagoCanalExterno>(detalles)
        };

        [TestMethod]
        public async Task VM_PagoEnLibras_PideLosPrepagos_EnsennaElAjusteYLoApunta()
        {
            CanalesExternosPagosViewModel vm = ViewModel();
            A.CallTo(() => _servicio.BuscarPrepagosAmazon(A<IEnumerable<string>>._)).Returns(Leidos(Prepago(PEDIDO, 36.31M)));

            await vm.ContabilizarPagoAsync(PagoGbp(Detalle("FBA " + PEDIDO, 35.99M)));

            A.CallTo(() => _servicio.BuscarPrepagosAmazon(A<IEnumerable<string>>.That.Matches(ids => ids.SequenceEqual(new[] { PEDIDO })))).MustHaveHappenedOnceExactly();
            StringAssert.Contains(_pregunta, "se ajusta 1 pedido:");
            StringAssert.Contains(_pregunta, "0,32 € al debe de 66800001");
            StringAssert.EndsWith(_pregunta, "¿Desea contabilizar el pago?");
            Assert.AreEqual(0.32M, _contabilizados.Single(a => a.Cuenta == "66800001" && a.Concepto == "Dif. cambio Pedido " + PEDIDO).Debe);
            StringAssert.Contains(_notificacion, "diferencia de cambio de 1 pedido");
            Assert.IsFalse(vm.EstaOcupado);
        }

        [TestMethod]
        public async Task VM_PasaDelTope_NoSeAjustaYSeAvisaAntes()
        {
            CanalesExternosPagosViewModel vm = ViewModel();
            A.CallTo(() => _servicio.BuscarPrepagosAmazon(A<IEnumerable<string>>._)).Returns(Leidos(Prepago(PEDIDO, 36.31M)));

            await vm.ContabilizarPagoAsync(PagoGbp(Detalle(PEDIDO, 18.00M)));

            StringAssert.Contains(_pregunta, "no se ajusta ningún pedido");
            StringAssert.Contains(_pregunta, "pasa del");
            Assert.IsFalse(_contabilizados.Any(a => a.Concepto.StartsWith("Dif. cambio Pedido")));
        }

        [TestMethod]
        public async Task VM_NoEncontradoYConVarios_SeAvisaYNoSeAjusta()
        {
            CanalesExternosPagosViewModel vm = ViewModel();
            PrepagosAmazonLeidos leidos = Leidos(Prepago(OTRO, 19.76M, numero: 2));
            leidos.NoEncontrados.Add(PEDIDO);
            leidos.ConVariosPrepagos.Add(OTRO);
            A.CallTo(() => _servicio.BuscarPrepagosAmazon(A<IEnumerable<string>>._)).Returns(leidos);

            await vm.ContabilizarPagoAsync(PagoGbp(Detalle(PEDIDO, 35.99M), Detalle(OTRO, 19.80M)));

            StringAssert.Contains(_pregunta, PEDIDO + ": no se encuentra su prepago");
            StringAssert.Contains(_pregunta, OTRO + ": tiene 2 prepagos apuntados");
            Assert.IsFalse(_contabilizados.Any(a => a.Concepto.StartsWith("Dif. cambio Pedido")));
        }

        [TestMethod]
        public async Task VM_LaApiNoLoTiene_ContabilizaComoAntesYLoDice()
        {
            CanalesExternosPagosViewModel vm = ViewModel();
            A.CallTo(() => _servicio.BuscarPrepagosAmazon(A<IEnumerable<string>>._))
                .Returns(PrepagosAmazonLeidos.NoLeidos("la API todavía no tiene la búsqueda de prepagos de los canales externos."));
            PagoCanalExterno pago = PagoGbp(Detalle(PEDIDO, 35.99M));

            await vm.ContabilizarPagoAsync(pago);

            StringAssert.Contains(_pregunta, "NO se ajusta ninguna, porque la API todavía no tiene");
            Assert.AreEqual(CanalesExternosPagosViewModel.GenerarApuntesContables(pago).Count, _contabilizados.Count);
            StringAssert.Contains(_notificacion, "sin ajustar la diferencia de cambio");
        }

        [TestMethod]
        public async Task VM_ElServicioLanza_ContabilizaSinAjuste()
        {
            CanalesExternosPagosViewModel vm = ViewModel();
            A.CallTo(() => _servicio.BuscarPrepagosAmazon(A<IEnumerable<string>>._)).ThrowsAsync(new InvalidOperationException("roto"));

            await vm.ContabilizarPagoAsync(PagoGbp(Detalle(PEDIDO, 35.99M)));

            StringAssert.Contains(_pregunta, "roto");
            Assert.IsNotNull(_contabilizados);
            Assert.IsFalse(_contabilizados.Any(a => a.Concepto.StartsWith("Dif. cambio Pedido")));
        }

        [TestMethod]
        public async Task VM_PagoEnEuros_NiPreguntaALaApiNiCambiaLaConfirmacion()
        {
            CanalesExternosPagosViewModel vm = ViewModel();
            PagoCanalExterno pago = PagoGbp(Detalle(PEDIDO, 35.99M));
            pago.MonedaOriginal = "EUR";

            await vm.ContabilizarPagoAsync(pago);

            A.CallTo(() => _servicio.BuscarPrepagosAmazon(A<IEnumerable<string>>._)).MustNotHaveHappened();
            Assert.AreEqual("¿Desea contabilizar el pago?", _pregunta);
            Assert.AreEqual("Se ha contabilizado correctamente el pago", _notificacion);
        }

        [TestMethod]
        public async Task VM_DiceQueNo_NoContabiliza()
        {
            CanalesExternosPagosViewModel vm = ViewModel(contesta: false);
            A.CallTo(() => _servicio.BuscarPrepagosAmazon(A<IEnumerable<string>>._)).Returns(Leidos(Prepago(PEDIDO, 36.31M)));

            await vm.ContabilizarPagoAsync(PagoGbp(Detalle(PEDIDO, 35.99M)));

            A.CallTo(() => _contabilidad.Contabilizar(A<List<PreContabilidadDTO>>._)).MustNotHaveHappened();
        }
    }
}

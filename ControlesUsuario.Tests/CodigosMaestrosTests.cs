using ControlesUsuario.Models;
using ControlesUsuario.Services;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace ControlesUsuario.Tests
{
    /// <summary>Nesto#669: los códigos de los campos enlazados: qué se busca, qué se rellena, qué se avisa y cómo se leen de la API.</summary>
    [TestClass]
    public class CodigosMaestrosTests
    {
        internal static CatalogoCodigosMaestros Catalogo() => new CatalogoCodigosMaestros(new Dictionary<string, IReadOnlyList<CodigoMaestro>>
        {
            ["CentroCoste"] = new[]
            {
                new CodigoMaestro { Codigo = "CA ", Descripcion = "Carlos ", Rellena = new Dictionary<string, string> { ["Delegacion"] = "ALG", ["Departamento"] = "ADM" } },
                new CodigoMaestro { Codigo = "SO", Rellena = new Dictionary<string, string> { ["Delegacion"] = "REI", ["Departamento"] = null } },
                new CodigoMaestro { Codigo = "VI", Anulado = true }
            },
            ["Delegacion"] = new[] { new CodigoMaestro { Codigo = "ALG" }, new CodigoMaestro { Codigo = "REI" } },
            ["Departamento"] = new[]
            {
                new CodigoMaestro { Codigo = "ADM", Descripcion = "Administración", DependeDe = new Dictionary<string, string> { ["Delegacion"] = "ALG" } },
                new CodigoMaestro { Codigo = "TIE", Descripcion = "Tienda", DependeDe = new Dictionary<string, string> { ["Delegacion"] = "REI" } }
            },
            ["Ruta"] = Array.Empty<CodigoMaestro>()
        });

        [TestMethod]
        public void Resolver_ComoEstaEnLaTabla_YLoQueRellena()
        {
            ResultadoCodigoMaestro r = ResolvedorCodigoMaestro.Resolver(Catalogo(), "CentroCoste", " ca ");
            Assert.AreEqual((true, "CA", "Carlos", false), (r.Encontrado, r.Codigo, r.Descripcion, r.Anulado));
            Assert.AreEqual("ALG|ADM", $"{r.Rellena["Delegacion"]}|{r.Rellena["Departamento"]}");
            CollectionAssert.AreEqual(new[] { "Delegacion" }, ResolvedorCodigoMaestro.Resolver(Catalogo(), "CentroCoste", "so").Rellena.Keys.ToArray(), "Lo que el centro no tiene no se rellena");
        }

        [TestMethod]
        public void Resolver_AnuladoSeResuelve_YLoQueNoExisteSeDice()
        {
            Assert.AreEqual("El código «VI» de centro de coste está anulado.", CodigosMaestrosDeLinea.Texto(ResolvedorCodigoMaestro.Resolver(Catalogo(), "CentroCoste", "vi")));
            ResultadoCodigoMaestro no = ResolvedorCodigoMaestro.Resolver(Catalogo(), "CentroCoste", "zz");
            Assert.AreEqual((false, "zz", (string)null), (no.Encontrado, no.Escrito, no.Codigo));
            Assert.AreEqual("No existe el código «zz» de centro de coste.", CodigosMaestrosDeLinea.Texto(no));
        }

        [TestMethod]
        public void Resolver_SiNoSePuedeSaber_Null()
        {
            Assert.IsNull(ResolvedorCodigoMaestro.Resolver(Catalogo(), "CentroCoste", "  "));
            Assert.IsNull(ResolvedorCodigoMaestro.Resolver(Catalogo(), "Vendedor", "NV"), "No se ha leído");
            Assert.IsNull(ResolvedorCodigoMaestro.Resolver(Catalogo(), "Ruta", "00"), "Una lista vacía no es saber que no existe");
            Assert.IsNull(ResolvedorCodigoMaestro.Resolver(null, "Ruta", "00"));
        }

        [TestMethod]
        public void Resolver_ElDepartamentoDentroDeSuDelegacion()
        {
            Assert.AreEqual("TIE", ResolvedorCodigoMaestro.Resolver(Catalogo(), "Departamento", "tie").Codigo, "Sin delegación, en cualquiera");
            Assert.AreEqual("TIE", ResolvedorCodigoMaestro.Resolver(Catalogo(), "Departamento", "tie", "rei ").Codigo);
            ResultadoCodigoMaestro no = ResolvedorCodigoMaestro.Resolver(Catalogo(), "Departamento", "tie", "ALG");
            Assert.AreEqual("No existe el código «tie» de departamento en la delegación «ALG».", CodigosMaestrosDeLinea.Texto(no));
        }

        // ---- la línea

        [TestMethod]
        public void Linea_RellenaAunqueHubiera_YNoPisaLoEscritoDespues()
        {
            var campos = new Dictionary<string, string> { ["CentroCoste"] = "ca", ["Delegacion"] = "REI", ["Departamento"] = "TIE" };
            var linea = new CodigosMaestrosDeLinea(c => campos.TryGetValue(c, out string v) ? v : null, (c, v) => campos[c] = v);
            ResultadoCodigoMaestro ca = ResolvedorCodigoMaestro.Resolver(Catalogo(), "CentroCoste", "ca");
            linea.Aplicar(ca, c => c == "Departamento");
            Assert.AreEqual("CA|REI|ADM", string.Join("|", campos.Values));
            linea.Aplicar(ca);
            Assert.AreEqual("CA|ALG|ADM", string.Join("|", campos.Values));

            campos["CentroCoste"] = "so";
            campos["Delegacion"] = "XXX";
            linea.Aplicar(ca);
            Assert.AreEqual("so|XXX|ADM", string.Join("|", campos.Values), "La respuesta llega tarde: ya hay otro código");
        }

        [TestMethod]
        public void Linea_LosAvisosSeVanAlCambiarElCampo_OElQueDepende()
        {
            var linea = new CodigosMaestrosDeLinea(c => c == "Departamento" ? "tie" : "vi", (c, v) => { });
            linea.Aplicar(ResolvedorCodigoMaestro.Resolver(Catalogo(), "Departamento", "tie", "ALG"));
            linea.Aplicar(ResolvedorCodigoMaestro.Resolver(Catalogo(), "CentroCoste", "vi"));
            StringAssert.Contains(linea.NoExisten, "«tie»");
            StringAssert.Contains(linea.Anulados, "«VI»");
            Assert.IsTrue(linea.Olvidar("Delegacion"));
            Assert.IsNull(linea.NoExisten);
            Assert.IsFalse(linea.Olvidar("Delegacion"));
            Assert.IsTrue(linea.Olvidar("CentroCoste"));
            Assert.IsNull(linea.Anulados);
        }

        // ---- el servicio

        private sealed class Api : HttpMessageHandler
        {
            public HttpStatusCode Estado { get; set; } = HttpStatusCode.OK;
            public List<string> Urls { get; } = new List<string>();
            public TaskCompletionSource<bool> Espera { get; set; }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Urls.Add(Uri.UnescapeDataString(request.RequestUri.PathAndQuery));
                if (Espera != null)
                {
                    _ = await Espera.Task;
                }
                return new HttpResponseMessage(Estado)
                {
                    Content = new StringContent(@"{""Empresa"":""1"",""Campos"":[{""Campo"":""CentroCoste"",""Codigos"":[{""Codigo"":""CA"",""Descripcion"":""Carlos"",""Anulado"":false,
                        ""Rellena"":{""Delegacion"":""ALG"",""Departamento"":""ADM""},""DependeDe"":null}]},{""Campo"":""Departamento"",""Codigos"":[{""Codigo"":""ADM"",""Rellena"":null,""DependeDe"":{""Delegacion"":""ALG""}}]}],
                        ""NoConocidos"":[""Raro""]}")
                };
            }
        }

        private static ServicioCodigosMaestros Servicio(Api api)
        {
            IClienteApiFactory fabrica = A.Fake<IClienteApiFactory>();
            A.CallTo(() => fabrica.Crear()).ReturnsLazily(() => new HttpClient(api, false) { BaseAddress = new Uri("https://api/api/") });
            return new ServicioCodigosMaestros(fabrica);
        }

        [TestMethod]
        public async Task Servicio_UnaLlamadaPorEmpresa_HastaQueSeVacia()
        {
            var api = new Api { Espera = new TaskCompletionSource<bool>() };
            ServicioCodigosMaestros servicio = Servicio(api);
            Task<CatalogoCodigosMaestros> una = servicio.CargarAsync("1  ", new[] { "CentroCoste", "Departamento", "Raro" });
            Task<CatalogoCodigosMaestros> otra = servicio.CargarAsync("1", new[] { "CentroCoste" });
            Assert.IsFalse(servicio.Catalogo("1").Conoce("CentroCoste"));
            api.Espera.SetResult(true);
            Assert.AreEqual("ALG", ResolvedorCodigoMaestro.Resolver(await una, "CentroCoste", "ca").Rellena["Delegacion"]);
            Assert.IsTrue((await otra).Conoce("CentroCoste"));
            Assert.IsFalse((await servicio.CargarAsync("1", new[] { "Raro" })).Conoce("Raro"));
            CollectionAssert.AreEqual(new[] { "/api/CodigosMaestros?empresa=1&campos=CentroCoste,Departamento,Raro" }, api.Urls);

            Assert.IsFalse(servicio.Catalogo("3").Conoce("CentroCoste"));
            servicio.Vaciar();
            Assert.IsFalse(servicio.Catalogo("1").Conoce("CentroCoste"));
            _ = await servicio.CargarAsync("1", new[] { "CentroCoste" });
            Assert.AreEqual(2, api.Urls.Count);
        }

        [TestMethod]
        public async Task Servicio_ConLaApiSinPublicar_NoLanzaNiInsiste()
        {
            var api = new Api { Estado = HttpStatusCode.NotFound };
            ServicioCodigosMaestros servicio = Servicio(api);
            DateTime ahora = new DateTime(2026, 12, 30);
            servicio.Ahora = () => ahora;
            Assert.IsFalse((await servicio.CargarAsync("1", new[] { "CentroCoste" })).Conoce("CentroCoste"));
            _ = await servicio.CargarAsync("1", new[] { "CentroCoste" });
            Assert.AreEqual(1, api.Urls.Count);
            api.Estado = HttpStatusCode.OK;
            ahora += ServicioCodigosMaestros.EsperaTrasFallo;
            Assert.IsTrue((await servicio.CargarAsync("1", new[] { "CentroCoste" })).Conoce("CentroCoste"));
        }
    }
}

using ControlesUsuario.Models;
using Nesto.Infrastructure.Contracts;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;

namespace ControlesUsuario.Services
{
    /// <summary>
    /// Nesto#669: los códigos de los campos enlazados (centro de coste, delegación…), leídos de la API una vez por empresa y guardados mientras
    /// Nesto esté abierto. Nunca lanza: sin la API (o con una anterior, que da 404) el catálogo no conoce el campo y la casilla se queda como si
    /// no estuviera enlazada.
    /// </summary>
    public interface IServicioCodigosMaestros
    {
        /// <summary>Lo que ya se ha leído, sin esperar. Nunca null.</summary>
        CatalogoCodigosMaestros Catalogo(string empresa);
        /// <summary>Lee en UNA llamada los campos que falten y devuelve todo lo que se sabe.</summary>
        Task<CatalogoCodigosMaestros> CargarAsync(string empresa, IEnumerable<string> campos);
        /// <summary>Olvida lo leído: la siguiente vez se vuelve a pedir.</summary>
        void Vaciar();
    }

    public class ServicioCodigosMaestros : IServicioCodigosMaestros
    {
        /// <summary>Tras un fallo no se vuelve a preguntar en cada casilla.</summary>
        internal static readonly TimeSpan EsperaTrasFallo = TimeSpan.FromMinutes(5);

        private sealed class DeUnaEmpresa
        {
            public CatalogoCodigosMaestros Catalogo { get; set; } = CatalogoCodigosMaestros.Vacio;
            /// <summary>Campo → la llamada que lo ha traído (o lo está trayendo).</summary>
            public Dictionary<string, Task> Pedidos { get; } = new Dictionary<string, Task>();
            public DateTime? NoPreguntarHasta { get; set; }
        }

        private readonly IClienteApiFactory _clienteApiFactory;
        private readonly object _cerrojo = new object();
        private Dictionary<string, DeUnaEmpresa> _empresas = new Dictionary<string, DeUnaEmpresa>();

        public ServicioCodigosMaestros(IClienteApiFactory clienteApiFactory)
            => _clienteApiFactory = clienteApiFactory ?? throw new ArgumentNullException(nameof(clienteApiFactory));

        internal Func<DateTime> Ahora { get; set; } = () => DateTime.UtcNow;

        public CatalogoCodigosMaestros Catalogo(string empresa)
        {
            lock (_cerrojo)
            {
                return _empresas.TryGetValue(Clave(empresa), out DeUnaEmpresa suyo) ? suyo.Catalogo : CatalogoCodigosMaestros.Vacio;
            }
        }

        public void Vaciar()
        {
            lock (_cerrojo)
            {
                _empresas = new Dictionary<string, DeUnaEmpresa>();
            }
        }

        public async Task<CatalogoCodigosMaestros> CargarAsync(string empresa, IEnumerable<string> campos)
        {
            string clave = Clave(empresa);
            List<string> pedidos = (campos ?? Enumerable.Empty<string>()).Where(c => !string.IsNullOrWhiteSpace(c)).Distinct().ToList();
            if (clave.Length == 0 || pedidos.Count == 0)
            {
                return Catalogo(clave);
            }
            DeUnaEmpresa suyo;
            Task espera;
            lock (_cerrojo)
            {
                if (!_empresas.TryGetValue(clave, out suyo))
                {
                    _empresas[clave] = suyo = new DeUnaEmpresa();
                }
                List<string> faltan = pedidos.Where(c => !suyo.Pedidos.ContainsKey(c)).ToList();
                if (faltan.Count > 0 && !(Ahora() < suyo.NoPreguntarHasta))
                {
                    var llamada = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    faltan.ForEach(c => suyo.Pedidos[c] = llamada.Task);
                    _ = LeerAsync(suyo, clave, faltan, llamada);
                }
                espera = Task.WhenAll(pedidos.Where(suyo.Pedidos.ContainsKey).Select(c => suyo.Pedidos[c]).Distinct().ToList());
            }
            await espera;
            lock (_cerrojo)
            {
                return suyo.Catalogo;
            }
        }

        private async Task LeerAsync(DeUnaEmpresa suyo, string empresa, List<string> campos, TaskCompletionSource<bool> llamada)
        {
            try
            {
                Dictionary<string, IReadOnlyList<CodigoMaestro>> leidos = await PedirAsync(empresa, campos).ConfigureAwait(false);
                lock (_cerrojo)
                {
                    suyo.Catalogo = suyo.Catalogo.Con(leidos);
                    suyo.NoPreguntarHasta = null;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[ServicioCodigosMaestros] {ex.Message}");
                lock (_cerrojo)
                {
                    campos.ForEach(c => suyo.Pedidos.Remove(c)); // se vuelve a intentar pasado un rato
                    suyo.NoPreguntarHasta = Ahora() + EsperaTrasFallo;
                }
            }
            finally
            {
                _ = llamada.TrySetResult(true);
            }
        }

        private async Task<Dictionary<string, IReadOnlyList<CodigoMaestro>>> PedirAsync(string empresa, List<string> campos)
        {
            using (HttpClient client = _clienteApiFactory.Crear())
            using (HttpResponseMessage respuesta = await client.GetAsync($"CodigosMaestros?empresa={Uri.EscapeDataString(empresa)}&campos={Uri.EscapeDataString(string.Join(",", campos))}").ConfigureAwait(false))
            {
                _ = respuesta.EnsureSuccessStatusCode();
                RespuestaApi leida = JsonConvert.DeserializeObject<RespuestaApi>(await respuesta.Content.ReadAsStringAsync().ConfigureAwait(false));
                return (leida?.Campos ?? new List<CampoApi>()).Where(c => !string.IsNullOrWhiteSpace(c?.Campo)).GroupBy(c => c.Campo).ToDictionary(g => g.Key,
                    g => (IReadOnlyList<CodigoMaestro>)g.SelectMany(c => c.Codigos ?? new List<CodigoMaestro>()).Where(c => !string.IsNullOrWhiteSpace(c?.Codigo)).ToList());
            }
        }

        private static string Clave(string empresa) => empresa?.Trim() ?? string.Empty;

        private class RespuestaApi
        {
            public List<CampoApi> Campos { get; set; }
        }

        private class CampoApi
        {
            public string Campo { get; set; }
            public List<CodigoMaestro> Codigos { get; set; }
        }
    }
}

using Nesto.Infrastructure.Contracts;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;

namespace Nesto.Infrastructure.Shared
{
    /// <summary>
    /// DelegatingHandler que adjunta el token JWT a cada petición saliente (si no lo trae ya).
    /// Así no depende de que cada llamada se acuerde de llamar a ConfigurarAutorizacion, y el
    /// usuario sale en ELMAH siempre que la app esté autenticada (en endpoints anónimos el token
    /// es opcional, pero si va, el servidor lo registra).
    /// <para>
    /// Si la API contesta 401 (token caducado), pide otro token y repite la petición UNA vez, sea cual sea el método: un 401 se
    /// contesta antes de hacer nada, así que repetir un POST no duplica. También con el token que ponga ConfigurarAutorizacion. Si
    /// no hay token nuevo o el segundo intento también da 401, esa respuesta llega tal cual a quien llama.
    /// </para>
    /// </summary>
    public class AuthTokenHandler : DelegatingHandler
    {
        private readonly IServicioAutenticacion _servicioAutenticacion;

        public AuthTokenHandler(IServicioAutenticacion servicioAutenticacion)
        {
            _servicioAutenticacion = servicioAutenticacion;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Headers.Authorization == null && _servicioAutenticacion != null)
            {
                string token = await _servicioAutenticacion.ObtenerTokenValidoAsync().ConfigureAwait(false);
                if (!string.IsNullOrEmpty(token))
                {
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                }
            }

            AuthenticationHeaderValue autorizacion = request.Headers.Authorization;
            bool puedeRenovar = _servicioAutenticacion != null
                && (autorizacion == null || string.Equals(autorizacion.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase));
            if (!puedeRenovar)
            {
                return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
            }

            // Lo que haría falta para repetirla se guarda ANTES de enviar: una redirección cambia el método, la dirección y el
            // contenido de la petición, y un contenido que se lee de un flujo no se puede enviar dos veces sin pasarlo a memoria.
            HttpMethod metodo = request.Method;
            Uri direccion = request.RequestUri;
            HttpContent contenido = request.Content;
            if (contenido != null)
            {
                await contenido.LoadIntoBufferAsync().ConfigureAwait(false);
            }

            HttpResponseMessage respuesta = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (respuesta.StatusCode != HttpStatusCode.Unauthorized)
            {
                return respuesta;
            }

            string tokenNuevo = await _servicioAutenticacion.RenovarTokenAsync(autorizacion?.Parameter).ConfigureAwait(false);
            if (string.IsNullOrEmpty(tokenNuevo))
            {
                return respuesta;
            }

            respuesta.Dispose();
            HttpRequestMessage repeticion = Copiar(request, metodo, direccion, contenido);
            repeticion.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokenNuevo);
            return await base.SendAsync(repeticion, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>La copia comparte el contenido con la original: no se libera aquí, lo hace quien creó la petición.</summary>
        private static HttpRequestMessage Copiar(HttpRequestMessage original, HttpMethod metodo, Uri direccion, HttpContent contenido)
        {
            var copia = new HttpRequestMessage(metodo, direccion)
            {
                Content = contenido,
                Version = original.Version,
                VersionPolicy = original.VersionPolicy
            };
            foreach (KeyValuePair<string, IEnumerable<string>> cabecera in original.Headers)
            {
                _ = copia.Headers.TryAddWithoutValidation(cabecera.Key, cabecera.Value);
            }
            foreach (KeyValuePair<string, object> opcion in original.Options)
            {
                ((IDictionary<string, object>)copia.Options)[opcion.Key] = opcion.Value;
            }
            return copia;
        }
    }
}

using System;
using System.Net.Http;
using System.Threading.Tasks;

namespace Nesto.Infrastructure.Contracts
{
    public interface IServicioAutenticacion
    {
        /// <summary>
        /// Obtiene un token JWT usando las credenciales de Windows del usuario actual
        /// </summary>
        /// <returns>Token JWT o null si falla la autenticación</returns>
        Task<string> ObtenerTokenWindowsAsync();

        /// <summary>
        /// Verifica si hay un token válido almacenado
        /// </summary>
        /// <returns>True si hay un token válido</returns>
        bool TieneTokenValido();

        /// <summary>
        /// Obtiene el token actual (si existe y es válido)
        /// </summary>
        /// <returns>Token actual o null</returns>
        string ObtenerTokenActual();

        /// <summary>
        /// Limpia el token almacenado
        /// </summary>
        void LimpiarToken();

        /// <summary>
        /// Configura el HttpClient con el token de autorización
        /// </summary>
        /// <param name="httpClient">HttpClient a configurar</param>
        /// <returns>True si se pudo configurar correctamente</returns>
        Task<bool> ConfigurarAutorizacion(HttpClient httpClient);

        /// <summary>
        /// Gestiona la lógica para obtener un token válido, ya sea reutilizando el existente o solicitando uno nuevo si es necesario.
        /// </summary>
        Task<string> ObtenerTokenValidoAsync();

        /// <summary>
        /// La API ha contestado 401 a una llamada hecha con <paramref name="tokenRechazado"/> (null si iba sin token): devuelve otro
        /// token con el que reintentarla. Si el guardado ya es otro (lo ha renovado otra llamada a la vez), devuelve ese sin pedir nada.
        /// </summary>
        /// <returns>El token nuevo, o null si no hay ninguno mejor (no se ha podido pedir, o el rechazado está recién obtenido y el
        /// 401 no es por caducidad)</returns>
        Task<string> RenovarTokenAsync(string tokenRechazado);

        /// <summary>
        /// Nesto#492: hasta cuándo (UTC) <see cref="TieneTokenValido"/> devolverá true con el token actual
        /// (su caducidad menos el margen); null si no hay token. Permite programar un único aviso en ese momento
        /// en vez de preguntar periódicamente.
        /// </summary>
        DateTime? TokenValidoHastaUtc { get; }

        /// <summary>
        /// Nesto#492: se ha obtenido, renovado o limpiado el token. Puede llegar desde cualquier hilo.
        /// </summary>
        event EventHandler TokenCambiado;
    }
}

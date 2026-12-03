using System;
using System.Net.Http;

namespace Nesto.Infrastructure.Contracts
{
    /// <summary>
    /// Crea instancias de HttpClient ya configuradas para llamar a NestoAPI:
    /// con BaseAddress y con el handler que adjunta el token JWT automáticamente.
    /// Usar esto en vez de 'New HttpClient' para que el usuario salga siempre en ELMAH.
    /// </summary>
    public interface IClienteApiFactory
    {
        HttpClient Crear();

        /// <summary>
        /// Nesto#639 (segunda tanda): para las llamadas largas que tenían su propio tiempo de espera (informes en PDF que tardan,
        /// importaciones): el cliente con ese <paramref name="tiempoEspera"/> y SIN reintentos, con el token y el aviso de bloqueos.
        /// Sin reintentos para no lanzar tres veces un trabajo pesado en el servidor ni convertir su error en un tiempo agotado.
        /// La implementación por defecto (solo la usan las fábricas de mentira de los tests) es <see cref="Crear"/> con el tiempo de espera.
        /// </summary>
        HttpClient CrearSinReintentos(TimeSpan tiempoEspera)
        {
            HttpClient cliente = Crear();
            cliente.Timeout = tiempoEspera;
            return cliente;
        }
    }
}

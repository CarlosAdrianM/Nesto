using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;

namespace Nesto.Modulos.Cajas.Services
{
    /// <summary>
    /// «Pago de un efecto liquidado» (Carlos 11/12/26): un error de api/Cobros con su código de estado y su <c>error.code</c>. El
    /// mensaje es el <c>error.message</c> de la API tal cual (de usted). Los 409 <see cref="EsPregunta"/> se enseñan y, si el usuario
    /// dice que sí, se repite con Confirmar = true; <see cref="NoDisponible"/> (503 sin tabla, 404 sin publicar) apaga el interruptor.
    /// </summary>
    public class CobrosApiException : ErrorApiCajasException
    {
        public const string EFECTO_NO_LIQUIDADO = "EFECTO_NO_LIQUIDADO";
        public const string EFECTO_YA_DEVUELTO = "EFECTO_YA_DEVUELTO";
        public const string COBRO_YA_RESERVADO = "COBRO_YA_RESERVADO";
        public const string COBRO_IMPORTE_NO_CUADRA = "COBRO_IMPORTE_NO_CUADRA";
        public const string COBRO_REPETIDO = "COBRO_REPETIDO";

        public CobrosApiException(int estado, string codigo, string mensaje) : base(mensaje)
        {
            Estado = estado;
            Codigo = codigo;
        }

        public int Estado { get; }
        public string Codigo { get; }

        /// <summary>409 que es una pregunta: se puede seguir con Confirmar = true.</summary>
        public bool EsPregunta => Estado == 409 &&
            (Codigo == COBRO_YA_RESERVADO || Codigo == COBRO_IMPORTE_NO_CUADRA || Codigo == COBRO_REPETIDO);

        /// <summary>La API aún no lo tiene (404: sin publicar) o le falta la tabla (503).</summary>
        public bool NoDisponible => Estado == 404 || Estado == 503;

        /// <summary>
        /// El error de una respuesta: <c>{ "error": { "code", "message" } }</c> (o los formatos antiguos de Web API, vía
        /// <see cref="ErroresApiCajas"/>). Sin mensaje legible, el contexto con el código de estado.
        /// </summary>
        public static CobrosApiException DesdeRespuesta(int estado, string cuerpo, string contexto)
        {
            string codigo = null;
            string mensaje = null;
            try
            {
                JObject json = string.IsNullOrWhiteSpace(cuerpo) ? null : JsonConvert.DeserializeObject<JObject>(cuerpo);
                if (json?["error"] is JObject error)
                {
                    codigo = error["code"]?.ToString();
                    mensaje = error["message"]?.ToString();
                }
            }
            catch (Exception)
            {
                // No es JSON (HTML de un 502…): el texto de contexto
            }
            if (string.IsNullOrWhiteSpace(mensaje))
            {
                mensaje = ErroresApiCajas.Detalle(cuerpo);
            }
            if (string.IsNullOrWhiteSpace(mensaje))
            {
                mensaje = $"{contexto} (error {estado}).";
            }
            return new CobrosApiException(estado, codigo, mensaje.Trim());
        }
    }
}

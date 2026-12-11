using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;

namespace Nesto.Modulos.Cajas.Services
{
    /// <summary>
    /// «Pago de un efecto liquidado» (Carlos 11/12/26): un error de api/Cobros (y del enlace de pago, POST api/Pagos) con su código de
    /// estado, su <c>error.code</c> y su <c>error.details.puedeConfirmar</c>. El mensaje es el <c>error.message</c> de la API tal cual
    /// (de usted). Solo los 409 <see cref="EsPregunta"/> (COBRO_IMPORTE_NO_CUADRA y COBRO_REPETIDO con puedeConfirmar = true) se
    /// preguntan y, si el usuario dice que sí, se repiten con Confirmar = true; EFECTO_NO_LIQUIDADO, EFECTO_YA_DEVUELTO y
    /// COBRO_YA_RESERVADO nunca. <see cref="NoDisponible"/> (503 sin tabla, 404) apaga el interruptor.
    /// </summary>
    public class CobrosApiException : ErrorApiCajasException
    {
        public const string EFECTO_NO_LIQUIDADO = "EFECTO_NO_LIQUIDADO";
        public const string EFECTO_YA_DEVUELTO = "EFECTO_YA_DEVUELTO";
        public const string COBRO_YA_RESERVADO = "COBRO_YA_RESERVADO";
        public const string COBRO_IMPORTE_NO_CUADRA = "COBRO_IMPORTE_NO_CUADRA";
        public const string COBRO_REPETIDO = "COBRO_REPETIDO";
        public const string COBROS_RESERVADOS_SIN_TABLA = "COBROS_RESERVADOS_SIN_TABLA";
        public const string RESERVA_NO_VIVA = "RESERVA_NO_VIVA";

        public CobrosApiException(int estado, string codigo, string mensaje, bool puedeConfirmar = false) : base(mensaje)
        {
            Estado = estado;
            Codigo = codigo;
            PuedeConfirmar = puedeConfirmar;
        }

        public int Estado { get; }
        public string Codigo { get; }

        /// <summary><c>error.details.puedeConfirmar</c> de la API (false si no viene).</summary>
        public bool PuedeConfirmar { get; }

        /// <summary>
        /// 409 que es una pregunta: se puede seguir con Confirmar = true. Solo COBRO_IMPORTE_NO_CUADRA y COBRO_REPETIDO, y solo si la
        /// API dice <c>puedeConfirmar</c> (un importe por debajo del efecto también es COBRO_IMPORTE_NO_CUADRA y no se confirma).
        /// </summary>
        public bool EsPregunta => Estado == 409 && PuedeConfirmar && (Codigo == COBRO_IMPORTE_NO_CUADRA || Codigo == COBRO_REPETIDO);

        /// <summary>
        /// Carlos 11/12/26: el desglose del 409 COBRO_IMPORTE_NO_CUADRA (<c>details.importeRecibo</c>, <c>gastosPrevistos</c>,
        /// <c>importe</c> y <c>maximo</c>); null si no viene.
        /// </summary>
        public decimal? ImporteRecibo { get; private set; }
        public decimal? GastosPrevistos { get; private set; }
        /// <summary><c>details.importe</c>: el importe que se ha pedido cobrar.</summary>
        public decimal? ImportePedido { get; private set; }
        /// <summary><c>details.maximo</c>: el recibo más los gastos previstos.</summary>
        public decimal? Maximo { get; private set; }

        private static decimal? LeerDecimal(JObject detalles, string nombre)
        {
            JToken valor = detalles?.GetValue(nombre, StringComparison.OrdinalIgnoreCase);
            return valor != null && (valor.Type == JTokenType.Float || valor.Type == JTokenType.Integer) ? valor.Value<decimal>() : (decimal?)null;
        }

        /// <summary>La API no lo tiene (404: sin publicar o el efecto ya no existe) o le falta la tabla (503).</summary>
        public bool NoDisponible => Estado == 404 || Estado == 503;

        /// <summary>
        /// El error de una respuesta: <c>{ "error": { "code", "message", "details": { "puedeConfirmar" } } }</c> (o los formatos
        /// antiguos de Web API, como el <c>{ "Message" }</c> de un 400, vía <see cref="ErroresApiCajas"/>). Sin mensaje legible, el
        /// contexto con el código de estado.
        /// </summary>
        public static CobrosApiException DesdeRespuesta(int estado, string cuerpo, string contexto)
        {
            string codigo = null;
            string mensaje = null;
            bool puedeConfirmar = false;
            JObject detalles = null;
            try
            {
                JObject json = string.IsNullOrWhiteSpace(cuerpo) ? null : JsonConvert.DeserializeObject<JObject>(cuerpo);
                if (json?["error"] is JObject error)
                {
                    codigo = error["code"]?.ToString();
                    mensaje = error["message"]?.ToString();
                    detalles = error.GetValue("details", StringComparison.OrdinalIgnoreCase) as JObject;
                    JToken confirmar = detalles?.GetValue("puedeConfirmar", StringComparison.OrdinalIgnoreCase);
                    puedeConfirmar = confirmar?.Type == JTokenType.Boolean && confirmar.Value<bool>();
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
            return new CobrosApiException(estado, codigo, mensaje.Trim(), puedeConfirmar)
            {
                ImporteRecibo = LeerDecimal(detalles, "importeRecibo"),
                GastosPrevistos = LeerDecimal(detalles, "gastosPrevistos"),
                ImportePedido = LeerDecimal(detalles, "importe"),
                Maximo = LeerDecimal(detalles, "maximo")
            };
        }
    }
}

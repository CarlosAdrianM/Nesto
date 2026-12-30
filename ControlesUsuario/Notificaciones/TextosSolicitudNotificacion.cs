using Nesto.Infrastructure.Contracts;
using System;
using System.Globalization;

namespace ControlesUsuario.Notificaciones
{
    /// <summary>Lo que enseña la campana de una pregunta que ya se ha contestado: qué se contestó, quién y cuándo.</summary>
    internal static class TextosSolicitudNotificacion
    {
        /// <summary>«Autorizada por Carlos a las 10:59» (con el día, si no es de hoy).</summary>
        public static string Resultado(EstadoSolicitudNotificacion estado, DateTime ahora)
        {
            string quien = Quien(estado);
            string porQuien = quien == null ? string.Empty : " por " + quien;
            string cuando = Cuando(estado?.Fecha, ahora);
            switch (estado?.Resultado?.Trim())
            {
                case "Autorizada":
                case "Denegada":
                case "Anulada":
                case "Cerrada":
                    return estado.Resultado.Trim() + porQuien + cuando;
                case "Telefonica":
                    return $"Autorizada por teléfono{(quien == null ? string.Empty : $" («{quien}»)")}{cuando}";
                case "ConReembolso":
                    return $"Contestada{porQuien}{cuando}: sale con reembolso";
                case "SinReembolso":
                    return $"Contestada{porQuien}{cuando}: sale sin reembolso";
                case "Entra":
                    return $"Contestada{porQuien}{cuando}: entra en el envío de hoy";
                case "NoEntra":
                    return $"Contestada{porQuien}{cuando}: va en un pedido nuevo";
                case "SinRespuesta":
                    return "Nadie contestó a tiempo: va en un pedido nuevo";
                default:
                    return "Ya contestada" + porQuien + cuando;
            }
        }

        /// <summary>«Ya la autorizó Carlos a las 10:59.»: para quien ha pulsado sobre una que ya estaba contestada.</summary>
        public static string YaResuelta(EstadoSolicitudNotificacion estado, DateTime ahora)
        {
            string quien = Quien(estado);
            string resultado = estado?.Resultado?.Trim();
            return quien != null && (resultado == "Autorizada" || resultado == "Denegada")
                ? $"Ya la {(resultado == "Autorizada" ? "autorizó" : "denegó")} {quien}{Cuando(estado.Fecha, ahora)}."
                : $"No hace falta contestar. {Resultado(estado, ahora)}.";
        }

        private static string Quien(EstadoSolicitudNotificacion estado) => string.IsNullOrWhiteSpace(estado?.Respondio) ? null : estado.Respondio.Trim();

        private static string Cuando(DateTime? fecha, DateTime ahora)
            => fecha == null
                ? string.Empty
                : (fecha.Value.Date == ahora.Date ? string.Empty : " el " + fecha.Value.ToString(fecha.Value.Year == ahora.Year ? "dd/MM" : "dd/MM/yyyy", CultureInfo.InvariantCulture))
                    + " a las " + fecha.Value.ToString("HH:mm", CultureInfo.InvariantCulture);
    }
}

using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;

namespace ControlesUsuario.Models
{
    /// <summary>
    /// NestoAPI#849 (01/12/26): lo que Nesto usa de la respuesta de <c>POST api/Pagos</c> (RespuestaIniciarPago de la API) al crear un
    /// enlace de pago: la página de pago (<see cref="UrlPaginaPago"/>) y los <see cref="Avisos"/>, que no bloquean (el enlace ya está creado).
    /// </summary>
    public class RespuestaEnlacePago
    {
        /// <summary>CodigosAvisoEnlacePago.PEDIDO_NO_GUARDADO de la API: el PedidoRelacionado no se ha guardado (no existe o es de otro cliente).</summary>
        public const string AVISO_PEDIDO_NO_GUARDADO = "PedidoNoGuardado";

        public string UrlPaginaPago { get; set; }
        public List<AvisoEnlacePago> Avisos { get; set; } = new List<AvisoEnlacePago>();

        /// <summary>
        /// Lo que se enseña como aviso al crear el enlace desde un pedido: hoy solo <see cref="AVISO_PEDIDO_NO_GUARDADO"/> (con el texto de la
        /// API). Null si no hay nada que avisar.
        /// </summary>
        [JsonIgnore]
        public string TextoAviso
        {
            get
            {
                List<string> textos = (Avisos ?? new List<AvisoEnlacePago>())
                    .Where(a => a != null && string.Equals(a.Codigo?.Trim(), AVISO_PEDIDO_NO_GUARDADO, StringComparison.OrdinalIgnoreCase))
                    .Select(a => string.IsNullOrWhiteSpace(a.Texto)
                        ? "No se ha podido asociar el pedido al enlace: el enlace se ha creado igual, sin pedido."
                        : a.Texto.Trim())
                    .Distinct()
                    .ToList();
                return textos.Count == 0 ? null : string.Join(Environment.NewLine, textos);
            }
        }

        /// <summary>El cuerpo de la respuesta de la API. Sin cuerpo o si no se entiende, una respuesta vacía (nunca null).</summary>
        public static RespuestaEnlacePago Leer(string cuerpo)
        {
            if (string.IsNullOrWhiteSpace(cuerpo))
            {
                return new RespuestaEnlacePago();
            }
            try
            {
                RespuestaEnlacePago respuesta = JsonConvert.DeserializeObject<RespuestaEnlacePago>(cuerpo) ?? new RespuestaEnlacePago();
                respuesta.Avisos ??= new List<AvisoEnlacePago>();
                return respuesta;
            }
            catch (JsonException)
            {
                return new RespuestaEnlacePago();
            }
        }

        /// <summary>
        /// NestoAPI#849: el <c>PedidoRelacionado</c> de la solicitud a partir del número de pedido que se tiene a la vista (un número positivo);
        /// si no lo es, null y la API saca el pedido del concepto, como siempre.
        /// </summary>
        public static int? PedidoRelacionado(string pedido)
            => int.TryParse(pedido?.Trim(), out int numero) && numero > 0 ? numero : (int?)null;
    }

    /// <summary>AvisoEnlacePago de la API: {Codigo, Texto}.</summary>
    public class AvisoEnlacePago
    {
        public string Codigo { get; set; }
        public string Texto { get; set; }
    }
}

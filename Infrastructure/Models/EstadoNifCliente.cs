namespace Nesto.Infrastructure.Models
{
    /// <summary>
    /// Retención de pedidos por NIF incorrecto (NestoAPI, Carlos 16/12/26): GET api/Clientes/{cliente}/EstadoNif. Con el NIF del cliente
    /// incorrecto (no está en el censo de la AEAT) y la retención encendida, sus pedidos se guardan pero quedan RETENIDOS: no salen ni se
    /// facturan hasta que se corrija el NIF.
    /// </summary>
    public class EstadoNifClienteDTO
    {
        public string Cliente { get; set; }
        public string Nif { get; set; }
        /// <summary>SinValidar, Correcto, Incorrecto, Excluido o Extranjero.</summary>
        public string Estado { get; set; }
        public string ResultadoAeat { get; set; }
        /// <summary>Sus pedidos se guardan pero quedan RETENIDOS.</summary>
        public bool RetienePedidos { get; set; }
        public bool RetencionEncendida { get; set; }
        /// <summary>El aviso que hay que enseñar al elegir el cliente (lo redacta la API); null si no hay nada que decir.</summary>
        public string Texto { get; set; }
    }

    /// <summary>LA regla del aviso al elegir el cliente, la misma en la plantilla de ventas y en el detalle del pedido. PURA.</summary>
    public static class ReglasAvisoNifCliente
    {
        public const string ESTADO_INCORRECTO = "Incorrecto";

        /// <summary>El texto del aviso, o null: solo con el NIF incorrecto y si la API ha dicho qué decir.</summary>
        public static string TextoAviso(EstadoNifClienteDTO estado)
        {
            if (estado == null || string.IsNullOrWhiteSpace(estado.Texto))
            {
                return null;
            }
            return estado.RetienePedidos || string.Equals(estado.Estado?.Trim(), ESTADO_INCORRECTO, System.StringComparison.OrdinalIgnoreCase)
                ? estado.Texto.Trim()
                : null;
        }

        /// <summary>La clave para no preguntar dos veces por el mismo cliente.</summary>
        public static string Clave(string cliente) => string.IsNullOrWhiteSpace(cliente) ? null : cliente.Trim().ToUpperInvariant();
    }
}

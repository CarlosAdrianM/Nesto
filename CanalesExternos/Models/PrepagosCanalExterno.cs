using System;
using System.Collections.Generic;

namespace Nesto.Modulos.CanalesExternos.Models
{
    /// <summary>
    /// Respuesta de POST api/Prepagos/CanalExterno/Buscar (RespuestaPrepagosCanalExternoDTO de NestoAPI, 03/12/26): el prepago en euros de
    /// cada AmazonOrderId, para la diferencia de cambio al contabilizar un pago de Amazon en otra divisa.
    /// </summary>
    public class RespuestaPrepagosCanalExterno
    {
        public List<PrepagoCanalExternoModel> Prepagos { get; set; } = new List<PrepagoCanalExternoModel>();
        /// <summary>Los ids sin ningún prepago en el plazo buscado.</summary>
        public List<string> NoEncontrados { get; set; } = new List<string>();
        /// <summary>Los ids con más de un prepago: Nesto avisa y no ajusta a ciegas.</summary>
        public List<string> ConVariosPrepagos { get; set; } = new List<string>();
        public DateTime? Desde { get; set; }
    }

    public class PrepagoCanalExternoModel
    {
        /// <summary>Sin el «FBA » delante.</summary>
        public string AmazonOrderId { get; set; }
        /// <summary>Suma de los prepagos de ese pedido, en euros.</summary>
        public decimal Importe { get; set; }
        /// <summary>Null si los prepagos del id no coinciden en la cuenta.</summary>
        public string CuentaContable { get; set; }
        public int? Pedido { get; set; }
        public bool Facturado { get; set; }
        public int NumeroPrepagos { get; set; }
    }

    /// <summary>
    /// Lo que la ventana de pagos necesita de la búsqueda de prepagos, ya juntado (una llamada por cada 500 ids). Con
    /// <see cref="Leidos"/> = false (API sin el endpoint, 403, error) se contabiliza como antes, sin ajuste, y se dice <see cref="Motivo"/>.
    /// </summary>
    public class PrepagosAmazonLeidos
    {
        public bool Leidos { get; set; }
        /// <summary>Por qué no se han podido leer (de usted, para enseñarlo tal cual).</summary>
        public string Motivo { get; set; }
        public Dictionary<string, PrepagoCanalExternoModel> Prepagos { get; } = new Dictionary<string, PrepagoCanalExternoModel>(StringComparer.OrdinalIgnoreCase);
        public List<string> NoEncontrados { get; } = new List<string>();
        public List<string> ConVariosPrepagos { get; } = new List<string>();

        public static PrepagosAmazonLeidos NoLeidos(string motivo) => new PrepagosAmazonLeidos { Leidos = false, Motivo = motivo };
    }
}

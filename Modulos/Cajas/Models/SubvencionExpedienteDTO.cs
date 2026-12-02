namespace Nesto.Modulos.Cajas.Models
{
    /// <summary>
    /// Respuesta de GET api/Bancos/SubvencionExpediente (NestoAPI, SubvencionesCurso.cs): lo que la API sabe del
    /// expediente de una subvención de curso de la Comunidad de Madrid para contabilizar un cobro. Solo los campos
    /// que usa la regla del cuadre de banco.
    /// </summary>
    public class SubvencionExpedienteDTO
    {
        /// <summary>Normalizado («2026/9543»).</summary>
        public string Expediente { get; set; }
        public bool Encontrado { get; set; }
        public string Curso { get; set; }
        public string CuentaSubvencion { get; set; }
        public string Delegacion { get; set; }
        public decimal? ImporteSubvencion { get; set; }
        public int NumeroPago { get; set; }
        public decimal? Porcentaje { get; set; }
        /// <summary>«Pago 35% inicio curso MPE0210 2026». Null si no es contabilizable.</summary>
        public string ConceptoPropuesto { get; set; }
        public decimal? PendienteExpediente { get; set; }
        public bool Contabilizable { get; set; }
        /// <summary>De usted; null si es contabilizable.</summary>
        public string MotivoNoContabilizable { get; set; }
        public string Aviso { get; set; }
    }
}

using System;

namespace Nesto.Modulos.Cajas.Models
{
    /// <summary>
    /// Respuesta de GET api/Bancos/EmbargoNominaPendiente (NestoAPI, Infraestructure/Contabilidad/EmbargoNominaPendiente.cs,
    /// Carlos 21/12/26): el embargo de nómina («Embargo …» al Haber de la 46500004) de ese importe todavía sin saldar entre 60 días
    /// antes y 5 días después del cargo. Solo los campos que usa <see cref="ReglasContabilizacion.ReglaEmbargo"/>.
    /// </summary>
    public class EmbargoNominaPendienteDTO
    {
        public string Empresa { get; set; }
        public string Cuenta { get; set; }
        public decimal Importe { get; set; }
        public DateTime Fecha { get; set; }
        /// <summary>Hay UN embargo pendiente de ese importe, sin ambigüedad.</summary>
        public bool Encontrado { get; set; }
        /// <summary>Hay pendientes de empleados distintos con el mismo importe: a mano.</summary>
        public bool Dudoso { get; set; }
        public int Pendientes { get; set; }
        /// <summary>«Embargo Miguel (Ayto. Torrejón)»: el concepto del apunte de nómina.</summary>
        public string Concepto { get; set; }
        /// <summary>El «Nº Documento» del apunte de nómina («NOMINA»).</summary>
        public string Documento { get; set; }
        public DateTime? FechaNomina { get; set; }
        /// <summary>De usted.</summary>
        public string Mensaje { get; set; }
    }
}

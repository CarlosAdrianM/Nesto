using System;

namespace Nesto.Modulos.Cajas.Models
{
    public class ExtractoClienteDTO
    {
        public int Id { get; set; }
        public string Empresa { get;set; }
        public string Cliente { get;set; }
        public string Nombre { get;set; }
        public string Contacto { get;set; }
        public string Tipo { get;set; }
        public DateTime Fecha { get;set; }
        public string Documento { get;set; }
        public string Efecto { get;set; }
        public string Concepto { get;set; }
        public decimal Importe { get;set; }
        public decimal ImportePendiente { get;set; }
        public DateTime Vencimiento { get;set; }
        public string Delegacion { get;set; }
        public string FormaVenta { get;set; }
        public string CCC { get;set; }
        public string Estado { get;set; }
        public string Vendedor { get; set; }
        public string Ruta { get; set; }
        public string Usuario { get;set; }

        /// <summary>
        /// «Pago de un efecto liquidado» (Carlos 11/12/26): si el apunte es un cobro reservado a un recibo girado que se espera
        /// devuelto, el recibo («NV2619417/1»); si no, vacío. Un apunte reservado no se puede elegir para liquidar.
        /// </summary>
        public string ReservadoA { get; set; }

        public bool EstaReservado => !string.IsNullOrWhiteSpace(ReservadoA);

        public string TextoReservado => EstaReservado ? $"Reservado al recibo {ReservadoA.Trim()}" : string.Empty;
    }
}

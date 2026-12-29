using System;
using System.Collections.Generic;

namespace Nesto.Modulos.Cajas.Models
{
    /// <summary>Nesto#669: un diario contable (GET api/DiarioContable/Diarios).</summary>
    public class DiarioContableModel
    {
        public string? Empresa { get; set; }
        public string Numero { get; set; } = string.Empty;
        public string? Descripcion { get; set; }
        /// <summary>Al contabilizar no se borran sus líneas: se quedan sin fecha.</summary>
        public bool Predefinido { get; set; }
        /// <summary>Solo se contabilizan las líneas marcadas como «Caja liquidada».</summary>
        public bool Caja { get; set; }
        public bool Sistema { get; set; }

        public string Texto => string.IsNullOrWhiteSpace(Descripcion) ? Numero : $"{Numero} · {Descripcion}";

        public string Aviso => string.Join(" ", new[]
        {
            Predefinido ? "Diario predefinido: al contabilizar, las líneas se quedan sin fecha para la próxima vez." : string.Empty,
            Caja ? "Diario de caja: solo se contabilizan las líneas marcadas como «Caja liquidada»." : string.Empty
        }).Trim();
    }

    /// <summary>Una línea como la manda y la recibe api/DiarioContable/Lineas.</summary>
    public class LineaDiarioModel
    {
        public int NumeroOrden { get; set; }
        public string? Empresa { get; set; }
        public string? Diario { get; set; }
        public string? TipoCuenta { get; set; }
        public string? TipoApunte { get; set; }
        public string? Cuenta { get; set; }
        public string? Contacto { get; set; }
        public string? Concepto { get; set; }
        public decimal Debe { get; set; }
        public decimal Haber { get; set; }
        public DateTime? Fecha { get; set; }
        public string? Documento { get; set; }
        public string? Efecto { get; set; }
        public int? Asiento { get; set; }
        public string? Contrapartida { get; set; }
        public string? Delegacion { get; set; }
        public string? FormaVenta { get; set; }
        public string? Departamento { get; set; }
        public string? CentroCoste { get; set; }
        public string? IvaClienteProveedor { get; set; }
        public string? IvaProducto { get; set; }
        public DateTime? FechaVencimiento { get; set; }
        public string? FormaPago { get; set; }
        public string? Vendedor { get; set; }
        public string? Ccc { get; set; }
        public int? Liquidado { get; set; }
        public string? Ruta { get; set; }
        public bool CajaLiquidada { get; set; }
        public string? DocumentoProveedor { get; set; }
        public string? Origen { get; set; }
        public string? TipoRuta { get; set; }
        public DateTime? FechaProveedor { get; set; }
        public string? Remesa { get; set; }
        public bool AsientoAutomatico { get; set; }
        public decimal ImporteIva { get; set; }
        public decimal ImporteApunte { get; set; }
        public string? NombreCuenta { get; set; }
        public string? NombreContrapartida { get; set; }
        public string? Usuario { get; set; }
        public string? Version { get; set; }
    }

    public class CuentaDiarioConsultaModel
    {
        public string? TipoCuenta { get; set; }
        public string? Cuenta { get; set; }
        public string? Contacto { get; set; }
    }

    public class CuentaDiarioModel
    {
        public string? TipoCuenta { get; set; }
        public string? Cuenta { get; set; }
        public string? Contacto { get; set; }
        public string? Nombre { get; set; }
        public bool Existe { get; set; }
        public bool Anulada { get; set; }
        public string? Mensaje { get; set; }
    }

    public class LineaEnPantallaModel
    {
        public int NumeroOrden { get; set; }
        public string? Version { get; set; }
    }

    public class PeticionContabilizarDiarioModel
    {
        public string? Empresa { get; set; }
        public string? Diario { get; set; }
        public bool Ensayo { get; set; } = true;
        public List<LineaEnPantallaModel> Lineas { get; set; } = new List<LineaEnPantallaModel>();
    }

    public class AvisoLineaDiarioModel
    {
        public int NumeroOrden { get; set; }
        public int? Asiento { get; set; }
        public string? Mensaje { get; set; }
    }

    public class ResultadoContabilizarDiarioModel
    {
        public const string DIARIO_CAMBIADO = "DIARIO_CAMBIADO";

        public bool Ensayo { get; set; }
        public bool Correcto { get; set; }
        public bool Contabilizado { get; set; }
        public string? Codigo { get; set; }
        public string? Mensaje { get; set; }
        public List<AvisoLineaDiarioModel> Errores { get; set; } = new List<AvisoLineaDiarioModel>();
        public List<AvisoLineaDiarioModel> Avisos { get; set; } = new List<AvisoLineaDiarioModel>();
        public int Lineas { get; set; }
        public int Asientos { get; set; }
        public int UltimoAsiento { get; set; }
    }
}

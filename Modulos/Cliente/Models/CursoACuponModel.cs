using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Nesto.Modulos.Cliente.Models
{
    /// <summary>
    /// Carlos 02/12/26 (NestoAPI, «Pasar el curso a cupón con IVA»): la respuesta de POST api/Eventos/Inscripciones/{id}/PasarCursoACupon
    /// (ResultadoCursoACuponDTO), en el ensayo y de verdad. El contrato es aditivo y sus detalles (céntimos, fin de mes, estado del
    /// cupón) pueden cambiar: aquí no se calcula nada, se pinta lo que venga.
    /// </summary>
    public class ResultadoCursoACuponModel
    {
        public int InscripcionId { get; set; }
        public bool Ensayo { get; set; }
        /// <summary>Ya estaba hecho antes de esta llamada: no se ha repetido nada.</summary>
        public bool YaHecho { get; set; }
        /// <summary>Null en el ensayo de algo sin empezar; EnCurso, Hecho o Error.</summary>
        public string Estado { get; set; }
        public string Evento { get; set; }
        public string Cliente { get; set; }
        public string Contacto { get; set; }
        public DocumentoCursoACuponModel FacturaCurso { get; set; }
        public DocumentoCursoACuponModel Rectificativa { get; set; }
        public FacturaCuponCursoACuponModel FacturaCupon { get; set; }
        public ExtractoCursoACuponModel Extracto { get; set; }
        public CuponCursoACuponModel Cupon { get; set; }
        /// <summary>«El curso deja de facturarse exento y pasa a llevar IVA: Nueva Visión ingresa X € de IVA que antes no ingresaba.»</summary>
        public string Aviso { get; set; }
        /// <summary>«El cliente factura a fin de mes: estas dos facturas saldrán hoy.» (null si no).</summary>
        public string AvisoFinDeMes { get; set; }
        public string Mensaje { get; set; }

        private static readonly CultureInfo ES = CultureInfo.GetCultureInfo("es-ES");

        internal static string Euros(decimal importe) => importe.ToString("N2", ES) + " €";

        /// <summary>«CV2600700» o, si todavía no existe (ensayo), «la rectificativa (serie RC)».</summary>
        internal static string Numero(DocumentoCursoACuponModel documento, string queEs)
        {
            if (!string.IsNullOrWhiteSpace(documento?.Numero))
            {
                return documento.Numero.Trim();
            }
            string serie = documento?.Serie?.Trim();
            return string.IsNullOrEmpty(serie) ? queEs : $"{queEs} (serie {serie})";
        }

        /// <summary>«La factura del curso que se rectifica: CV2600700 del 05/11/2026, 100,00 €.»</summary>
        public string TextoFacturaCurso
        {
            get
            {
                if (FacturaCurso == null)
                {
                    return null;
                }
                string fecha = FacturaCurso.Fecha.HasValue ? $" del {FacturaCurso.Fecha.Value:dd/MM/yyyy}" : string.Empty;
                return $"{Numero(FacturaCurso, "la factura del curso")}{fecha}, {Euros(FacturaCurso.Importe)}.";
            }
        }

        /// <summary>«Rectificativa: la rectificativa (serie RC), −100,00 €.» o con su número una vez hecha.</summary>
        public string TextoRectificativa => Rectificativa == null
            ? null
            : $"{Numero(Rectificativa, "la rectificativa")}, {Euros(Rectificativa.Importe)}.";

        /// <summary>«Factura nueva (serie NV): base 82,64 €, IVA 21 % 17,35 €, total 99,99 €.»</summary>
        public string TextoFacturaCupon
        {
            get
            {
                if (FacturaCupon == null)
                {
                    return null;
                }
                string texto = $"{Numero(FacturaCupon, "la factura nueva")}: base {Euros(FacturaCupon.Base)}, "
                    + $"IVA {FacturaCupon.PorcentajeIva.ToString("0.##", ES)} % {Euros(FacturaCupon.Iva)}";
                if (FacturaCupon.Recargo != 0)
                {
                    texto += $", recargo {FacturaCupon.PorcentajeRecargo.ToString("0.##", ES)} % {Euros(FacturaCupon.Recargo)}";
                }
                return texto + $", total {Euros(FacturaCupon.Total)}.";
            }
        }

        /// <summary>Lo que hay que enseñar bien visible: el aviso del IVA, el de fin de mes, el del cupón y el mensaje (sin repetir).</summary>
        public List<string> Avisos
        {
            get
            {
                List<string> avisos = new();
                foreach (string aviso in new[] { Aviso, AvisoFinDeMes, Cupon?.Aviso, Mensaje })
                {
                    string limpio = aviso?.Trim();
                    if (!string.IsNullOrEmpty(limpio) && !avisos.Any(a => a.Contains(limpio) || limpio.Contains(a)))
                    {
                        avisos.Add(limpio);
                    }
                }
                return avisos;
            }
        }

        /// <summary>Los dos números de las facturas creadas, para el aviso de después: «Rectificativa RC… y factura del cupón NV….».</summary>
        public string TextoFacturasCreadas
        {
            get
            {
                string rectificativa = Rectificativa?.Numero?.Trim();
                string cupon = FacturaCupon?.Numero?.Trim();
                if (string.IsNullOrEmpty(rectificativa) && string.IsNullOrEmpty(cupon))
                {
                    return null;
                }
                return $"Rectificativa del curso: {(string.IsNullOrEmpty(rectificativa) ? "(sin número)" : rectificativa)}. "
                    + $"Factura del cupón con IVA: {(string.IsNullOrEmpty(cupon) ? "(sin número)" : cupon)}.";
            }
        }
    }

    public class DocumentoCursoACuponModel
    {
        public string Empresa { get; set; }
        public int? Pedido { get; set; }
        /// <summary>Null en el ensayo (todavía no existe).</summary>
        public string Numero { get; set; }
        public string Serie { get; set; }
        public DateTime? Fecha { get; set; }
        /// <summary>Total del documento (negativo en la rectificativa).</summary>
        public decimal Importe { get; set; }
    }

    public class FacturaCuponCursoACuponModel : DocumentoCursoACuponModel
    {
        public string Producto { get; set; }
        public string Texto { get; set; }
        public decimal Base { get; set; }
        public decimal PorcentajeIva { get; set; }
        public decimal Iva { get; set; }
        public decimal PorcentajeRecargo { get; set; }
        public decimal Recargo { get; set; }
        public decimal Total { get; set; }
    }

    public class ExtractoCursoACuponModel
    {
        /// <summary>Pendiente (ensayo o sin hacer), Liquidada o SinLiquidar.</summary>
        public string EstadoLiquidacion { get; set; }
        public decimal ImporteRectificativa { get; set; }
        public decimal ImporteFacturaCupon { get; set; }
        public decimal QuedaPendiente { get; set; }
        public string Texto { get; set; }
    }

    public class CuponCursoACuponModel
    {
        public string Codigo { get; set; }
        public decimal Importe { get; set; }
        public string Estado { get; set; }
        public int? UsadoEnPedido { get; set; }
        public string FacturaUso { get; set; }
        public string Texto { get; set; }
        /// <summary>Null si está canjeado; si no, que el cargo se compensará al usarlo o que no se compensará.</summary>
        public string Aviso { get; set; }
    }
}

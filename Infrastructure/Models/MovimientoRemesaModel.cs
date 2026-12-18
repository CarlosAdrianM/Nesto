using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Nesto.Infrastructure.Models
{
    /// <summary>
    /// Efecto incluido en una remesa de cobro (Nesto#340, Fase 1C.14 slice 3).
    /// Los JsonProperty mapean los nombres ASCII del DTO del API a los que bindea Remesas.xaml,
    /// que venían de la entidad EF ExtractoCliente (con acentos y "º").
    /// </summary>
    public class MovimientoRemesaModel
    {
        public int Id { get; set; }

        [JsonProperty("Cliente")]
        public string Número { get; set; }

        public string Contacto { get; set; }

        [JsonProperty("Documento")]
        public string Nº_Documento { get; set; }

        public string Efecto { get; set; }
        public string Concepto { get; set; }
        public decimal Importe { get; set; }

        [JsonProperty("Ccc")]
        public string CCC { get; set; }

        // Slice 5: el grid de detalle de impagados pinta también la fecha del efecto.
        public DateTime Fecha { get; set; }

        // Carlos 18/12/26: las columnas Importe Pdte., Fecha Vto., Ruta y Vendedor de Impagados salían siempre en blanco
        // porque el modelo no las traía. Con una API anterior siguen en blanco (null).
        public decimal? ImportePdte { get; set; }
        public DateTime? FechaVto { get; set; }
        public string Ruta { get; set; }
        public string Vendedor { get; set; }

        /// <summary>
        /// Nesto#666 (18/12/26): cómo se avisó al cliente antes de girar el recibo devuelto (solo en la pestaña Impagados). Null con
        /// una API anterior, en los apuntes de gastos o si la API no ha podido leer las gestiones: las columnas quedan en blanco.
        /// </summary>
        public AvisoImpagadoModel Aviso { get; set; }

        /// <summary>Columna «Aviso»: «Correo estándar», «Correo», «WhatsApp» o «Llamada»; vacío sin aviso.</summary>
        [JsonIgnore]
        public string TextoAviso => Aviso?.Texto ?? string.Empty;

        /// <summary>Columna «Nota»: la nota de la gestión que manda; vacía si no hay.</summary>
        [JsonIgnore]
        public string NotaAviso => Aviso?.Nota ?? string.Empty;

        /// <summary>Tooltip de la fila: todas las gestiones con quién, cuándo, resultado y nota. Null (sin tooltip) si no hay nada que contar.</summary>
        [JsonIgnore]
        public string DetalleAviso => Aviso?.Detalle();
    }

    /// <summary>Nesto#666: el bloque Aviso de GET api/Remesas/Impagados/Movimientos (los textos los pone la API).</summary>
    public class AvisoImpagadoModel
    {
        public const string TIPO_CORREO_ESTANDAR = "CorreoEstandar";

        public string Tipo { get; set; }
        public string Texto { get; set; }
        public string Usuario { get; set; }
        public DateTime? Fecha { get; set; }
        public string Resultado { get; set; }
        public string TextoResultado { get; set; }
        public string Nota { get; set; }
        public List<GestionAvisoImpagadoModel> Gestiones { get; set; } = new List<GestionAvisoImpagadoModel>();

        /// <summary>
        /// Texto del tooltip: con el correo estándar, que no se apuntó ninguna gestión; si no, una línea por gestión, por orden de fecha
        /// («02/12/26 10:30 · Llamada · Carmen · Dice que habrá saldo: se gira · nota»).
        /// </summary>
        public string Detalle()
        {
            List<GestionAvisoImpagadoModel> gestiones = (Gestiones ?? new List<GestionAvisoImpagadoModel>()).Where(g => g != null).ToList();
            if (gestiones.Count == 0)
            {
                return string.Equals(Tipo, TIPO_CORREO_ESTANDAR, StringComparison.OrdinalIgnoreCase)
                    ? "Sin gestiones apuntadas antes de girar: se le mandó el correo estándar, como a todos."
                    : null;
            }
            return "Gestiones antes de girar:" + Environment.NewLine + string.Join(Environment.NewLine, gestiones.Select(g => g.Linea()));
        }
    }

    /// <summary>Nesto#666: una gestión del recibo devuelto.</summary>
    public class GestionAvisoImpagadoModel
    {
        public string Tipo { get; set; }
        public string Texto { get; set; }
        public string Usuario { get; set; }
        public DateTime Fecha { get; set; }
        public string Resultado { get; set; }
        public string TextoResultado { get; set; }
        public string Nota { get; set; }

        public string Linea()
        {
            IEnumerable<string> partes = new[]
            {
                Fecha.ToString("dd'/'MM'/'yy HH':'mm", System.Globalization.CultureInfo.InvariantCulture),
                Texto ?? Tipo,
                Usuario,
                TextoResultado ?? Resultado,
                Nota
            };
            return string.Join(" · ", partes.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim()));
        }
    }
}

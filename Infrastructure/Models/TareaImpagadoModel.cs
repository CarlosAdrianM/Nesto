using System;

namespace Nesto.Infrastructure.Models
{
    /// <summary>
    /// Efecto de un asiento de impagados con los datos del cliente, para crear las tareas de
    /// Planner de gestión de cobro (Nesto#340, Fase 1C.14 slice 8). El DTO del API ya viene
    /// con nombres ASCII y los textos recortados.
    /// </summary>
    public class TareaImpagadoModel
    {
        public string Cliente { get; set; }
        public string Contacto { get; set; }
        public DateTime Fecha { get; set; }
        public decimal Importe { get; set; }
        public string Concepto { get; set; }
        public string Vendedor { get; set; }
        public string NombreCliente { get; set; }
        public string Direccion { get; set; }
        public string Ruta { get; set; }
        public string NombreEmpresa { get; set; }

        /// <summary>
        /// Carlos 23/12/26: cómo se avisó al cliente antes de girar el recibo (el mismo bloque de la pestaña Impagados, Nesto#666).
        /// Null con una API anterior o si la API no ha podido leer las gestiones: la tarea sale como siempre.
        /// </summary>
        public AvisoImpagadoModel Aviso { get; set; }

        /// <summary>
        /// Lo que se escribe en la descripción de la tarea de Planner para este recibo: qué recibo es, cómo se avisó (llamada,
        /// WhatsApp, correo o solo el correo estándar) y cada gestión con su nota. Null si no se sabe el aviso.
        /// </summary>
        public string TextoAvisoTarea()
        {
            if (Aviso == null)
            {
                return null;
            }
            var es = System.Globalization.CultureInfo.GetCultureInfo("es-ES");
            string recibo = $"Recibo del {Fecha.ToString("dd'/'MM'/'yyyy", es)} de {Importe.ToString("N2", es)} €";
            var gestiones = (Aviso.Gestiones ?? new System.Collections.Generic.List<GestionAvisoImpagadoModel>()).FindAll(g => g != null);
            if (gestiones.Count == 0)
            {
                return string.Equals(Aviso.Tipo, AvisoImpagadoModel.TIPO_CORREO_ESTANDAR, StringComparison.OrdinalIgnoreCase)
                    ? $"{recibo}: antes de girarlo solo se le mandó el correo estándar (no hay ninguna gestión apuntada)."
                    : $"{recibo}: aviso antes de girarlo: {Aviso.Texto ?? Aviso.Tipo}.";
            }
            return $"{recibo}: aviso antes de girarlo: {Aviso.Texto ?? Aviso.Tipo}. Gestiones:" + Environment.NewLine
                + string.Join(Environment.NewLine, gestiones.ConvertAll(g => "- " + g.Linea()));
        }

        /// <summary>
        /// La descripción de la tarea con el aviso de este recibo al final. Si ya lo lleva (se han creado dos veces las tareas del
        /// mismo asiento) o no hay aviso, la descripción tal cual.
        /// </summary>
        public static string DescripcionConAviso(string descripcion, string textoAviso)
        {
            if (string.IsNullOrWhiteSpace(textoAviso) || (descripcion != null && descripcion.Contains(textoAviso)))
            {
                return descripcion;
            }
            return string.IsNullOrWhiteSpace(descripcion)
                ? textoAviso
                : descripcion.TrimEnd() + Environment.NewLine + Environment.NewLine + textoAviso;
        }
    }
}

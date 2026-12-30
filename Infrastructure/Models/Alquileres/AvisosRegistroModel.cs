using System.Collections.Generic;
using System.Linq;

namespace Nesto.Infrastructure.Models.Alquileres
{
    /// <summary>NestoAPI#913 (30/12/26): un aviso de un registro de Alquileres (GET api/Aparatos/Avisos), con el texto de la API.</summary>
    public class AvisoAparatoModel
    {
        public string Motivo { get; set; }
        public string Texto { get; set; }

        /// <summary>El nombre corto para la columna; lo que no se conoce sale tal cual.</summary>
        public static string Corto(string motivo)
        {
            switch (motivo)
            {
                case "SerieRepetidaEnInmovilizado": return "Serie en dos inmovilizados";
                case "SerieNoCoincideConInmovilizado": return "Otra serie en el inmovilizado";
                case "InmovilizadoSinSerie": return "Ficha del inmovilizado sin serie";
                case "InmovilizadoSinFicha": return "Inmovilizado sin ficha";
                case "RegistroEnStockPeroVendido": return "En stock, pero vendido";
                case "RegistroEnStockPeroInmovilizado": return "En stock, pero inmovilizado";
                case "SerieRepetida": return "Serie en dos registros";
                case "SerieEscritaDeDosFormas": return "Serie escrita de dos formas";
                default: return motivo;
            }
        }
    }

    /// <summary>Los avisos de un registro. La API solo manda los registros que tienen alguno.</summary>
    public class AvisosRegistroModel
    {
        public string Empresa { get; set; }
        public int Registro { get; set; }
        public List<AvisoAparatoModel> Avisos { get; set; } = new List<AvisoAparatoModel>();

        public string TextoCorto => string.Join(" · ", (Avisos ?? new List<AvisoAparatoModel>()).Select(a => AvisoAparatoModel.Corto(a.Motivo)).Distinct());
        public string TextoCompleto => string.Join("\n", (Avisos ?? new List<AvisoAparatoModel>()).Select(a => a.Texto).Where(t => !string.IsNullOrWhiteSpace(t)));
    }
}

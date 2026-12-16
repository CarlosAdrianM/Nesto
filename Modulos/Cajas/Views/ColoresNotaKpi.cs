using Nesto.Modulos.Cajas.Models;
using System.Collections.Generic;
using System.Windows.Media;

namespace Nesto.Modulos.Cajas.Views
{
    /// <summary>
    /// Calidad (NestoAPI#914): EL COLOR de cada nota en Nesto (Carlos 16/12/26): la mejor verde, la peor roja; Mal = rojo, Regular = naranja,
    /// Bien = azul, Excelente = verde. El gris, solo para «sin nota» y lo provisional. UN solo sitio: lo usan la tabla del tablero
    /// (EstiloNota y el valor de TableroKpiView, por x:Static) y el gráfico de la evolución (GraficoEvolucionKpi). Los valores son los de la API
    /// (NestoAPI, Infraestructure/Calidad/Tablero/ColoresNotaKpi.cs), que los usa en los correos y las encuestas: si cambian, en los dos.
    /// Dos juegos por nota: intenso (puntos del gráfico) y suave (fondo claro con texto oscuro: la tabla y las bandas). El color nunca va
    /// solo: siempre con el texto de la nota.
    /// </summary>
    public static class ColoresNotaKpi
    {
        public const string MAL_INTENSO = "#C62828";
        public const string MAL_FONDO = "#F8D7DA";
        public const string MAL_TEXTO = "#842029";

        public const string REGULAR_INTENSO = "#BF5000";
        public const string REGULAR_FONDO = "#FFE5D0";
        public const string REGULAR_TEXTO = "#7A3E00";

        public const string BIEN_INTENSO = "#1565C0";
        public const string BIEN_FONDO = "#CFE2FF";
        public const string BIEN_TEXTO = "#084298";

        public const string EXCELENTE_INTENSO = "#2E7D32";
        public const string EXCELENTE_FONDO = "#D1E7DD";
        public const string EXCELENTE_TEXTO = "#0F5132";

        /// <summary>Sin nota y provisional.</summary>
        public const string GRIS_INTENSO = "#757575";

        public static Brush MalIntenso { get; } = Congelado(MAL_INTENSO);
        public static Brush MalFondo { get; } = Congelado(MAL_FONDO);
        public static Brush MalTexto { get; } = Congelado(MAL_TEXTO);
        public static Brush RegularIntenso { get; } = Congelado(REGULAR_INTENSO);
        public static Brush RegularFondo { get; } = Congelado(REGULAR_FONDO);
        public static Brush RegularTexto { get; } = Congelado(REGULAR_TEXTO);
        public static Brush BienIntenso { get; } = Congelado(BIEN_INTENSO);
        public static Brush BienFondo { get; } = Congelado(BIEN_FONDO);
        public static Brush BienTexto { get; } = Congelado(BIEN_TEXTO);
        public static Brush ExcelenteIntenso { get; } = Congelado(EXCELENTE_INTENSO);
        public static Brush ExcelenteFondo { get; } = Congelado(EXCELENTE_FONDO);
        public static Brush ExcelenteTexto { get; } = Congelado(EXCELENTE_TEXTO);
        public static Brush GrisIntenso { get; } = Congelado(GRIS_INTENSO);

        /// <summary>Las claves de las cuatro notas con su (intenso, fondo, texto), en hexadecimal: para los tests de contraste.</summary>
        public static IReadOnlyDictionary<string, (string Intenso, string Fondo, string Texto)> Hex { get; } =
            new Dictionary<string, (string, string, string)>
            {
                { ReglasTableroKpi.NOTA_POOR, (MAL_INTENSO, MAL_FONDO, MAL_TEXTO) },
                { ReglasTableroKpi.NOTA_FAIR, (REGULAR_INTENSO, REGULAR_FONDO, REGULAR_TEXTO) },
                { ReglasTableroKpi.NOTA_GOOD, (BIEN_INTENSO, BIEN_FONDO, BIEN_TEXTO) },
                { ReglasTableroKpi.NOTA_FANTASTIC, (EXCELENTE_INTENSO, EXCELENTE_FONDO, EXCELENTE_TEXTO) }
            };

        /// <summary>El tono vivo de la nota (puntos del gráfico); el gris sin nota o provisional.</summary>
        public static Brush Intenso(string? clave) => clave switch
        {
            ReglasTableroKpi.NOTA_POOR => MalIntenso,
            ReglasTableroKpi.NOTA_FAIR => RegularIntenso,
            ReglasTableroKpi.NOTA_GOOD => BienIntenso,
            ReglasTableroKpi.NOTA_FANTASTIC => ExcelenteIntenso,
            _ => GrisIntenso
        };

        /// <summary>El fondo suave de la nota (celdas y bandas del gráfico); transparente sin nota.</summary>
        public static Brush Fondo(string? clave) => clave switch
        {
            ReglasTableroKpi.NOTA_POOR => MalFondo,
            ReglasTableroKpi.NOTA_FAIR => RegularFondo,
            ReglasTableroKpi.NOTA_GOOD => BienFondo,
            ReglasTableroKpi.NOTA_FANTASTIC => ExcelenteFondo,
            _ => Brushes.Transparent
        };

        private static Brush Congelado(string color)
        {
            var pincel = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
            pincel.Freeze();
            return pincel;
        }
    }
}

using FakeItEasy;
using Nesto.Modulos.Cajas.Interfaces;
using Nesto.Modulos.Cajas.Models;
using Nesto.Modulos.Cajas.ViewModels;

namespace CajasTests
{
    /// <summary>
    /// Calidad: tablero de KPI (NestoAPI#914). El gráfico de la evolución de la fila elegida (Carlos 03/12/26: «Son muy intuitivos y de un
    /// solo vistazo se sabe cómo va la cosa») y la mediana del resto de compañeros para comparar. Aquí, la geometría pura y la serie del
    /// ViewModel.
    /// </summary>
    [TestClass]
    public class GraficoEvolucionKpiTests
    {
        private static readonly DateTime LUNES = new DateTime(2026, 11, 2);

        private static PuntoSerieKpi Punto(int semana, decimal? valor, string? color = "GOOD", bool provisional = false, decimal? mediana = null)
            => new PuntoSerieKpi { Semana = LUNES.AddDays(7 * semana), Valor = valor, ClaveColor = color, EsProvisional = provisional, MedianaResto = mediana };

        private static SerieEvolucionKpi Serie(params PuntoSerieKpi[] puntos) => new SerieEvolucionKpi { Unidad = "Porcentaje", Puntos = puntos.ToList() };

        // ---------- Orden, huecos y provisionales ----------

        [TestMethod]
        public void Calcular_OrdenCronologico_LaMasAntiguaALaIzquierda()
        {
            GraficoEvolucionCalculado g = GeometriaGraficoEvolucion.Calcular(Serie(Punto(2, 30M), Punto(0, 10M), Punto(1, 20M)));

            Assert.IsTrue(g.HayDatos);
            CollectionAssert.AreEqual(new[] { 10M, 20M, 30M }, g.Puntos.Select(p => p.Valor).ToArray());
            CollectionAssert.AreEqual(new[] { 0.0, 0.5, 1.0 }, g.Puntos.Select(p => p.X).ToArray());
            CollectionAssert.AreEqual(new[] { "02/11", "09/11", "16/11" }, g.EtiquetasX.Select(e => e.Texto).ToArray());
            Assert.IsTrue(g.Puntos[0].Y < g.Puntos[1].Y && g.Puntos[1].Y < g.Puntos[2].Y, "Más valor, más arriba");
            Assert.AreEqual(2, g.Tramos.Count);
        }

        [TestMethod]
        public void Calcular_SemanaSinValor_HuecoSinCeroInventado()
        {
            GraficoEvolucionCalculado g = GeometriaGraficoEvolucion.Calcular(Serie(Punto(0, 50M), Punto(1, null), Punto(2, 60M), Punto(3, 70M)));

            Assert.AreEqual(3, g.Puntos.Count, "La semana sin valor no tiene punto");
            Assert.AreEqual(4, g.EtiquetasX.Count, "Pero sí su sitio en el eje X");
            Assert.AreEqual(1, g.Tramos.Count, "Solo el tramo de la 2 a la 3: la línea no cruza el hueco");
            Assert.AreEqual(2 / 3.0, g.Tramos[0].X1, 1e-9);
            Assert.IsFalse(g.Marcas.Any(m => m.Valor < 0));
        }

        [TestMethod]
        public void Calcular_Provisionales_DetrasPuntoHuecoYTramoDiscontinuo()
        {
            GraficoEvolucionCalculado g = GeometriaGraficoEvolucion.Calcular(Serie(
                Punto(2, 85M, ReglasTableroKpi.COLOR_PROVISIONAL, provisional: true), Punto(0, 80M), Punto(1, 82M)));

            Assert.IsTrue(g.Puntos.Last().EsProvisional);
            Assert.AreEqual(1.0, g.Puntos.Last().X);
            Assert.IsFalse(g.Tramos[0].Discontinuo, "Entre cerradas, continuo");
            Assert.IsTrue(g.Tramos[1].Discontinuo, "Hacia la provisional, discontinuo");
        }

        [TestMethod]
        public void Calcular_SinSemanasConValor_ElTextoYNadaMas()
        {
            foreach (SerieEvolucionKpi? serie in new[] { null, Serie(), Serie(Punto(0, null), Punto(1, null)) })
            {
                GraficoEvolucionCalculado g = GeometriaGraficoEvolucion.Calcular(serie);

                Assert.IsFalse(g.HayDatos);
                Assert.AreEqual(GeometriaGraficoEvolucion.MENSAJE_SIN_DATOS, g.Mensaje);
                Assert.AreEqual(0, g.Puntos.Count);
                Assert.AreEqual(0, g.Marcas.Count);
            }
        }

        [TestMethod]
        public void Calcular_UnaSemana_UnPuntoSueltoEnMedio()
        {
            GraficoEvolucionCalculado g = GeometriaGraficoEvolucion.Calcular(Serie(Punto(0, 42M)));

            Assert.IsTrue(g.HayDatos);
            Assert.AreEqual(1, g.Puntos.Count);
            Assert.AreEqual(0.5, g.Puntos[0].X);
            Assert.AreEqual(0, g.Tramos.Count);
            Assert.IsTrue(g.Puntos[0].Y > 0 && g.Puntos[0].Y < 1);
        }

        // ---------- Escala ----------

        [TestMethod]
        public void Escala_ValoresIguales_SinDivisionPorCero()
        {
            GraficoEvolucionCalculado g = GeometriaGraficoEvolucion.Calcular(new SerieEvolucionKpi
            {
                Unidad = "Euros",
                Puntos = new List<PuntoSerieKpi> { Punto(0, 500M), Punto(1, 500M), Punto(2, 500M) }
            });

            Assert.IsTrue(g.Maximo > g.Minimo);
            Assert.IsTrue(g.Minimo <= 500M && g.Maximo >= 500M);
            Assert.IsTrue(g.Puntos.All(p => !double.IsNaN(p.Y) && p.Y > 0 && p.Y < 1));
        }

        [TestMethod]
        public void Escala_TodoCero_SinDivisionPorCero()
        {
            GraficoEvolucionCalculado g = GeometriaGraficoEvolucion.Calcular(Serie(Punto(0, 0M), Punto(1, 0M)));

            Assert.AreEqual(0M, g.Minimo, "Sin negativos en los datos, el eje no baja de 0");
            Assert.IsTrue(g.Maximo > 0M);
            Assert.IsTrue(g.Puntos.All(p => !double.IsNaN(p.Y)));
        }

        [TestMethod]
        public void Escala_RedondaConAireYDeTresACincoMarcas()
        {
            GraficoEvolucionCalculado g = GeometriaGraficoEvolucion.Calcular(Serie(Punto(0, 81M), Punto(1, 93M)));

            Assert.IsTrue(g.Minimo < 81M && g.Maximo > 93M, "Con aire por los dos lados");
            Assert.IsTrue(g.Maximo <= 100M, "Un porcentaje no pasa de 100");
            Assert.IsTrue(g.Marcas.Count >= 3 && g.Marcas.Count <= 6, $"Marcas: {g.Marcas.Count}");
            Assert.AreEqual(0.0, g.Marcas.First().Y, 1e-9);
            Assert.AreEqual(1.0, g.Marcas.Last().Y, 1e-9);
            Assert.IsTrue(g.Marcas.All(m => m.Texto.EndsWith(" %")));
        }

        [TestMethod]
        public void PasoRedondo_UnoDosDosYMedioCinco()
        {
            Assert.AreEqual(5M, GeometriaGraficoEvolucion.PasoRedondo(4.1M));
            Assert.AreEqual(2M, GeometriaGraficoEvolucion.PasoRedondo(1.3M));
            Assert.AreEqual(250M, GeometriaGraficoEvolucion.PasoRedondo(210M));
            Assert.AreEqual(0.1M, GeometriaGraficoEvolucion.PasoRedondo(0.1M));
            Assert.AreEqual(1M, GeometriaGraficoEvolucion.PasoRedondo(0M));
        }

        [TestMethod]
        public void TextoMarca_ConLaUnidad()
        {
            Assert.AreEqual("1.250 €", GeometriaGraficoEvolucion.TextoMarca(1250M, 250M, "Euros"));
            Assert.AreEqual("80 %", GeometriaGraficoEvolucion.TextoMarca(80M, 5M, "Porcentaje"));
            Assert.AreEqual("2,5 %", GeometriaGraficoEvolucion.TextoMarca(2.5M, 0.5M, "Porcentaje"));
            Assert.AreEqual("12 ud.", GeometriaGraficoEvolucion.TextoMarca(12M, 2M, "Unidades"));
        }

        [TestMethod]
        public void Regresion_TextoMarca_PasoDe2Coma5_NoRedondeaLaMarca()
        {
            // Visto en la imagen del gráfico (03/12/26): con paso 2,5 las marcas 92,5 y 97,5 salían «93 %» y «98 %», encima de la línea
            // de 92,5 y con la banda del umbral 92 por debajo de «93 %».
            Assert.AreEqual("92,5 %", GeometriaGraficoEvolucion.TextoMarca(92.5M, 2.5M, "Porcentaje"));
            Assert.AreEqual("95,0 %", GeometriaGraficoEvolucion.TextoMarca(95M, 2.5M, "Porcentaje"));
            Assert.AreEqual("0,25", GeometriaGraficoEvolucion.TextoMarca(0.25M, 0.25M, null));
        }

        [TestMethod]
        public void Regresion_Calcular_UnaSemanaConUmbrales_MarcasSinRedondear()
        {
            var serie = Serie(Punto(0, 96M, mediana: 94M));
            serie.Umbrales = new UmbralesKpiModel { CortePoorFair = 92M, CorteFairGood = 95M, CorteGoodFantastic = 97.5M };

            GraficoEvolucionCalculado g = GeometriaGraficoEvolucion.Calcular(serie);

            Assert.AreEqual(2.5M, g.Marcas[1].Valor - g.Marcas[0].Valor, "El caso de la imagen: paso de 2,5");
            CollectionAssert.AreEqual(g.Marcas.Select(m => m.Valor.ToString("#,##0.0", System.Globalization.CultureInfo.GetCultureInfo("es-ES")) + " %").ToArray(),
                g.Marcas.Select(m => m.Texto).ToArray(), "Cada marca dice el valor exacto de su línea");
        }

        // ---------- Bandas de los umbrales ----------

        [TestMethod]
        public void Bandas_MasEsMejor_LoBuenoArriba()
        {
            var serie = Serie(Punto(0, 60M), Punto(1, 95M));
            serie.Sentido = "MasEsMejor";
            serie.Umbrales = new UmbralesKpiModel { CortePoorFair = 70M, CorteFairGood = 80M, CorteGoodFantastic = 90M };

            GraficoEvolucionCalculado g = GeometriaGraficoEvolucion.Calcular(serie);

            CollectionAssert.AreEqual(new[] { "POOR", "FAIR", "GOOD", "FANTASTIC" }, g.Bandas.Select(b => b.ClaveColor).ToArray(), "De abajo arriba");
            Assert.AreEqual(0.0, g.Bandas.First().YDesde, 1e-9);
            Assert.AreEqual(1.0, g.Bandas.Last().YHasta, 1e-9);
        }

        [TestMethod]
        public void Bandas_MenosEsMejor_LoBuenoAbajo()
        {
            var serie = new SerieEvolucionKpi
            {
                Unidad = "Euros", Sentido = "MenosEsMejor",
                Umbrales = new UmbralesKpiModel { CortePoorFair = 500M, CorteFairGood = 300M, CorteGoodFantastic = 100M },
                Puntos = new List<PuntoSerieKpi> { Punto(0, 50M), Punto(1, 600M) }
            };

            GraficoEvolucionCalculado g = GeometriaGraficoEvolucion.Calcular(serie);

            CollectionAssert.AreEqual(new[] { "FANTASTIC", "GOOD", "FAIR", "POOR" }, g.Bandas.Select(b => b.ClaveColor).ToArray(), "De abajo arriba");
            Assert.IsTrue(g.Puntos[0].Y < g.Puntos[1].Y, "El eje no se invierte: lo bueno queda abajo por las bandas");
        }

        [TestMethod]
        public void Escala_IncluyeLosUmbrales()
        {
            var serie = Serie(Punto(0, 92M), Punto(1, 95M));
            serie.Umbrales = new UmbralesKpiModel { CortePoorFair = 70M, CorteFairGood = 80M, CorteGoodFantastic = 90M };

            GraficoEvolucionCalculado g = GeometriaGraficoEvolucion.Calcular(serie);

            Assert.IsTrue(g.Minimo <= 70M, "Se ven todos los cortes");
            Assert.AreEqual(4, g.Bandas.Count);
        }

        [TestMethod]
        public void SinUmbrales_SinBandas()
        {
            Assert.AreEqual(0, GeometriaGraficoEvolucion.Calcular(Serie(Punto(0, 1M), Punto(1, 2M))).Bandas.Count);
        }

        // ---------- Mediana del resto ----------

        [TestMethod]
        public void Mediana_EscalaComunConLaFila()
        {
            GraficoEvolucionCalculado g = GeometriaGraficoEvolucion.Calcular(Serie(Punto(0, 50M, mediana: 20M), Punto(1, 55M, mediana: 90M)));

            Assert.IsTrue(g.HayMediana);
            Assert.IsTrue(g.Minimo <= 20M && g.Maximo >= 90M, "La mediana entra en la escala");
            Assert.AreEqual(2, g.PuntosMediana.Count);
            Assert.AreEqual(1, g.TramosMediana.Count);
            Assert.IsTrue(g.TramosMediana.All(t => t.Discontinuo));
            Assert.IsTrue(g.PuntosMediana[1].Y > g.Puntos[1].Y, "90 por encima de 55 en el mismo eje");
        }

        [TestMethod]
        public void Mediana_HuecosIndependientesDeLosDeLaFila()
        {
            GraficoEvolucionCalculado g = GeometriaGraficoEvolucion.Calcular(Serie(
                Punto(0, 50M, mediana: 40M), Punto(1, null, mediana: 42M), Punto(2, 55M, mediana: null), Punto(3, 60M, mediana: 45M)));

            Assert.AreEqual(3, g.Puntos.Count);
            Assert.AreEqual(1, g.Tramos.Count, "La fila: hueco en la semana 1");
            Assert.AreEqual(3, g.PuntosMediana.Count);
            Assert.AreEqual(1, g.TramosMediana.Count, "La mediana: hueco en la semana 2");
            Assert.AreEqual(0.0, g.TramosMediana[0].X1, 1e-9);
            Assert.AreEqual(1 / 3.0, g.TramosMediana[0].X2, 1e-9);
        }

        [TestMethod]
        public void SinMediana_NiLineaNiLeyenda()
        {
            GraficoEvolucionCalculado g = GeometriaGraficoEvolucion.Calcular(Serie(Punto(0, 50M), Punto(1, 55M)));

            Assert.IsFalse(g.HayMediana);
            Assert.AreEqual(0, g.TramosMediana.Count);
        }

        // ---------- La serie del ViewModel ----------

        private static EvolucionKpiModel Evolucion(bool conMediana) => new EvolucionKpiModel
        {
            Kpi = "PedidoPerfecto", Nombre = "Pedido perfecto", Unidad = "Porcentaje", Sentido = "MasEsMejor", Disponible = true,
            Semanas = new List<SemanaKpiModel>
            {
                new SemanaKpiModel { Semana = new DateTime(2026, 11, 2), Valor = 91M, Nota = "FANTASTIC", MedianaResto = conMediana ? 85M : null, DuenosResto = conMediana ? 4 : 0 },
                new SemanaKpiModel { Semana = new DateTime(2026, 10, 26), Valor = null },
                new SemanaKpiModel { Semana = new DateTime(2026, 10, 19), Valor = 75M, Nota = "FAIR" }
            },
            Provisionales = new List<SemanaProvisionalKpiModel>
            {
                new SemanaProvisionalKpiModel { Semana = new DateTime(2026, 11, 9), Valor = 88M, NotaProvisional = "GOOD", CerradaEl = new DateTime(2026, 12, 7),
                    MedianaResto = conMediana ? 80.5M : null, DuenosResto = conMediana ? 3 : 0 }
            },
            Umbrales = new UmbralesKpiModel { CortePoorFair = 70M, CorteFairGood = 80M, CorteGoodFantastic = 90M }
        };

        private static async Task<TableroKpiViewModel> ViewModelConEvolucion(EvolucionKpiModel evolucion)
        {
            ITableroKpiService servicio = A.Fake<ITableroKpiService>();
            A.CallTo(() => servicio.LeerEvolucion(A<string>._, A<string?>._, A<string?>._, A<int>._)).Returns(Task.FromResult(evolucion));
            var vm = new TableroKpiViewModel(servicio);
            await vm.CargarEvolucionAsync(new FilaValorKpi { Kpi = "PedidoPerfecto", NombreKpi = "Pedido perfecto", TipoDueno = "Vendedor", Dueno = "JE" });
            return vm;
        }

        [TestMethod]
        public async Task ViewModel_ElegirFila_RellenaLaSerieEnOrdenConLasProvisionalesDetras()
        {
            TableroKpiViewModel vm = await ViewModelConEvolucion(Evolucion(conMediana: true));

            SerieEvolucionKpi serie = vm.SerieEvolucion!;
            Assert.IsNotNull(serie);
            CollectionAssert.AreEqual(new[] { new DateTime(2026, 10, 19), new DateTime(2026, 10, 26), new DateTime(2026, 11, 2), new DateTime(2026, 11, 9) },
                serie.Puntos.Select(p => p.Semana).ToArray());
            CollectionAssert.AreEqual(new decimal?[] { 75M, null, 91M, 88M }, serie.Puntos.Select(p => p.Valor).ToArray(), "Sin valor: null, nunca 0");
            Assert.AreEqual("FAIR", serie.Puntos[0].ClaveColor);
            Assert.IsTrue(serie.Puntos[3].EsProvisional);
            Assert.AreEqual(ReglasTableroKpi.COLOR_PROVISIONAL, serie.Puntos[3].ClaveColor);
            Assert.AreEqual("Semana del 02/11/2026: 91,0 % · FANTASTIC", serie.Puntos[2].Descripcion);
            Assert.AreEqual("MasEsMejor", serie.Sentido);
            Assert.AreEqual(90M, serie.Umbrales!.CorteGoodFantastic);
            Assert.AreEqual("Vendedor JE", vm.LeyendaSerie);
        }

        [TestMethod]
        public async Task ViewModel_ConMediana_ColumnaToolTipYLeyenda()
        {
            TableroKpiViewModel vm = await ViewModelConEvolucion(Evolucion(conMediana: true));

            Assert.IsTrue(vm.HayMedianaEvolucion);
            Assert.AreEqual("85,0 %", vm.SemanasEvolucion[0].TextoMedianaResto);
            Assert.AreEqual(string.Empty, vm.SemanasEvolucion[1].TextoMedianaResto, "Sin mediana: vacía");
            Assert.AreEqual("80,5 %", vm.ProvisionalesEvolucion[0].TextoMedianaResto);
            Assert.AreEqual("Mediana del resto (4): 85,0 %", vm.SerieEvolucion!.Puntos[2].DescripcionMediana);
            Assert.IsNull(vm.SerieEvolucion.Puntos[0].DescripcionMediana);
        }

        [TestMethod]
        public async Task ViewModel_ApiAnteriorSinMediana_ComoSiNoExistiera()
        {
            TableroKpiViewModel vm = await ViewModelConEvolucion(Evolucion(conMediana: false));

            Assert.IsFalse(vm.HayMedianaEvolucion);
            Assert.IsTrue(vm.SemanasEvolucion.All(s => s.TextoMedianaResto == string.Empty));
            Assert.IsFalse(GeometriaGraficoEvolucion.Calcular(vm.SerieEvolucion).HayMediana);
        }

        [TestMethod]
        public async Task ViewModel_CambiarDeSemana_VaciaLaSerie()
        {
            ITableroKpiService servicio = A.Fake<ITableroKpiService>();
            A.CallTo(() => servicio.LeerTablero(A<DateTime?>._)).Returns(Task.FromResult(new TableroSemanaModel { Semana = new DateTime(2026, 11, 23) }));
            A.CallTo(() => servicio.LeerEvolucion(A<string>._, A<string?>._, A<string?>._, A<int>._)).Returns(Task.FromResult(Evolucion(conMediana: true)));
            var vm = new TableroKpiViewModel(servicio) { Hoy = () => new DateTime(2026, 11, 30) };
            await vm.CargarEvolucionAsync(new FilaValorKpi { Kpi = "PedidoPerfecto", TipoDueno = "Vendedor", Dueno = "JE" });
            Assert.IsNotNull(vm.SerieEvolucion);

            await vm.CargarAsync(null);

            Assert.IsNull(vm.SerieEvolucion);
            Assert.IsFalse(vm.HayMedianaEvolucion);
            Assert.AreEqual(TableroKpiViewModel.LEYENDA_USTED, vm.LeyendaSerie);
        }

        [TestMethod]
        public async Task ViewModel_ErrorAlLeerLaEvolucion_SinSerie()
        {
            ITableroKpiService servicio = A.Fake<ITableroKpiService>();
            A.CallTo(() => servicio.LeerEvolucion(A<string>._, A<string?>._, A<string?>._, A<int>._)).ThrowsAsync(new HttpRequestException("Sin red"));
            var vm = new TableroKpiViewModel(servicio);

            await vm.CargarEvolucionAsync(new FilaValorKpi { Kpi = "PedidoPerfecto", TipoDueno = "Vendedor", Dueno = "JE" });

            Assert.IsNull(vm.SerieEvolucion);
            Assert.IsTrue(vm.HayAvisoEvolucion);
        }
    }
}

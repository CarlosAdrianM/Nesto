using FakeItEasy;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Modulos.Cajas;
using Nesto.Modulos.Cajas.Interfaces;
using Nesto.Modulos.Cajas.Models;
using Nesto.Modulos.Cajas.Services;
using Nesto.Modulos.Cajas.ViewModels;
using System.Net;
using System.Windows;

namespace CajasTests
{
    /// <summary>
    /// Calidad: tablero de KPI (NestoAPI#914). Carlos 30/11/26: «El tablero de dirección lo ponemos solo para mí»: solo sale con
    /// Calidad.VerTableroKpi = 1. Solo lectura: el tablero de una semana y, al elegir una fila, su evolución.
    /// </summary>
    [TestClass]
    public class TableroKpiTests
    {
        private static readonly DateTime HOY = new DateTime(2026, 11, 30); // lunes
        private static readonly DateTime SEMANA_PASADA = new DateTime(2026, 11, 23);

        private ITableroKpiService _servicio = null!;

        [TestInitialize]
        public void Inicializar()
        {
            _servicio = A.Fake<ITableroKpiService>();
            A.CallTo(() => _servicio.LeerTablero(A<DateTime?>._)).ReturnsLazily((DateTime? s) => Task.FromResult(Tablero(s ?? SEMANA_PASADA)));
        }

        private TableroKpiViewModel CrearViewModel() => new TableroKpiViewModel(_servicio) { Hoy = () => HOY };

        private static TableroSemanaModel Tablero(DateTime semana) => new TableroSemanaModel
        {
            Semana = semana,
            Kpis = new List<KpiTableroModel>
            {
                new KpiTableroModel
                {
                    Kpi = "PerdidaDesconocida", Nombre = "Pérdida desconocida", Unidad = "Euros", Sentido = "MenosEsMejor", Disponible = true, Cerrada = true,
                    Valores = new List<ValorTableroModel>
                    {
                        new ValorTableroModel { TipoDueno = "Almacen", Dueno = "ALG", Valor = 1234.4M, Nota = "FAIR", Detalle = "12 productos" },
                        new ValorTableroModel { TipoDueno = "Almacen", Dueno = "REI", Valor = 80M }
                    }
                },
                new KpiTableroModel
                {
                    Kpi = "PedidoPerfecto", Nombre = "Pedido perfecto", Unidad = "Porcentaje", Sentido = "MasEsMejor", Disponible = true, Cerrada = false,
                    Provisional = true, DisponibleEl = new DateTime(2026, 12, 21),
                    Aviso = "Provisional: esta semana aún no está cerrada para este indicador y puede cambiar hasta el 21/12/2026.",
                    Valores = new List<ValorTableroModel>
                    {
                        new ValorTableroModel { TipoDueno = "Vendedor", Dueno = "JE", Valor = 92.5M, NotaProvisional = "GOOD" }
                    }
                },
                new KpiTableroModel
                {
                    Kpi = "ReenviadoSinCoste", Nombre = "Reenviado sin coste", Unidad = "Euros", Disponible = false, Aviso = "Todavía no disponible."
                }
            }
        };

        // ---------- Visibilidad: el parámetro Calidad.VerTableroKpi ----------

        [TestMethod]
        public void TextoDeNota_EnEspanolYElColorSigueConLaClave()
        {
            // Carlos 09/12/26: se enseña Mal, Regular, Bien, Excelente; el color sigue eligiéndose con la clave de la API
            Assert.AreEqual("Mal", ReglasTableroKpi.TextoDeNota("POOR"));
            Assert.AreEqual("Regular", ReglasTableroKpi.TextoDeNota("fair"));
            Assert.AreEqual("Bien", ReglasTableroKpi.TextoDeNota(" GOOD "));
            Assert.AreEqual("Excelente", ReglasTableroKpi.TextoDeNota("FANTASTIC"));
            Assert.AreEqual("Excelente", ReglasTableroKpi.TextoNota("FANTASTIC", null, false, false));
            Assert.AreEqual("FANTASTIC", ReglasTableroKpi.ColorNota("FANTASTIC", false, false));
            Assert.AreEqual(ReglasTableroKpi.SIN_UMBRAL, ReglasTableroKpi.TextoNota(null, null, false, false));
        }

        [TestMethod]
        public void PuedeVerTablero_SoloConUno()
        {
            Assert.IsTrue(ReglasTableroKpi.PuedeVerTablero("1"));
            Assert.IsTrue(ReglasTableroKpi.PuedeVerTablero(" 1 "));
            Assert.IsFalse(ReglasTableroKpi.PuedeVerTablero("0"));
            Assert.IsFalse(ReglasTableroKpi.PuedeVerTablero(null));
            Assert.IsFalse(ReglasTableroKpi.PuedeVerTablero(string.Empty));
            Assert.IsFalse(ReglasTableroKpi.PuedeVerTablero("SI"));
        }

        private static async Task<CajasMenuBarViewModel> MenuConParametro(Func<Task<string>> lectura)
        {
            IConfiguracion configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.leerParametro(A<string>._, Parametros.Claves.CalidadVerTableroKpi)).ReturnsLazily(lectura);
            var menu = new CajasMenuBarViewModel(A.Fake<IServicioNavegacion>(), configuracion);
            await menu.CargaPermisoTableroKpi;
            return menu;
        }

        [TestMethod]
        public async Task Menu_ConElParametroAUno_SaleElTablero()
        {
            CajasMenuBarViewModel menu = await MenuConParametro(() => Task.FromResult("1"));

            Assert.IsTrue(menu.PuedeVerTableroKpi);
            Assert.AreEqual(Visibility.Visible, menu.TableroKpiVisible);
            Assert.IsTrue(menu.AbrirTableroKpiCommand.CanExecute(null));
        }

        [TestMethod]
        public async Task Menu_ConElParametroACero_NoSale()
        {
            CajasMenuBarViewModel menu = await MenuConParametro(() => Task.FromResult("0"));

            Assert.IsFalse(menu.PuedeVerTableroKpi);
            Assert.AreEqual(Visibility.Collapsed, menu.TableroKpiVisible);
            Assert.IsFalse(menu.AbrirTableroKpiCommand.CanExecute(null));
        }

        [TestMethod]
        public async Task Menu_SiNoSePuedeLeerElParametro_NoSaleYNoLanza()
        {
            CajasMenuBarViewModel menu = await MenuConParametro(() => Task.FromException<string>(new HttpRequestException("Sin red")));

            Assert.IsFalse(menu.PuedeVerTableroKpi);
            Assert.AreEqual(Visibility.Collapsed, menu.TableroKpiVisible);
        }

        [TestMethod]
        public void Menu_AbrirTablero_AbreSuVista()
        {
            IServicioNavegacion navegacion = A.Fake<IServicioNavegacion>();
            var menu = new CajasMenuBarViewModel(navegacion, A.Fake<IConfiguracion>());

            menu.AbrirTableroKpiCommand.Execute(null);

            A.CallTo(() => navegacion.RequestNavigate("MainRegion", Cajas.TABLERO_KPI_VIEW)).MustHaveHappenedOnceExactly();
        }

        // ---------- Carga ----------

        [TestMethod]
        public async Task Cargar_SinSemana_LaPasadaConSusKpis()
        {
            TableroKpiViewModel vm = CrearViewModel();

            await vm.CargarAsync(null);

            A.CallTo(() => _servicio.LeerTablero(null)).MustHaveHappenedOnceExactly();
            Assert.AreEqual(SEMANA_PASADA, vm.Semana);
            Assert.AreEqual("Semana del 23/11/2026 al 29/11/2026", vm.TextoSemana);
            Assert.AreEqual(3, vm.Kpis.Count);
            Assert.IsFalse(vm.HayError);

            KpiTableroVista perdida = vm.Kpis[0];
            Assert.AreEqual("Pérdida desconocida", perdida.Nombre);
            Assert.AreEqual(2, perdida.Filas.Count);
            FilaValorKpi alg = perdida.Filas[0];
            Assert.AreEqual("Almacen ALG", alg.DuenoParaMostrar);
            Assert.AreEqual("1.234 €", alg.Valor);
            Assert.AreEqual("Regular", alg.Nota);
            Assert.AreEqual("FAIR", alg.ColorNota);
            Assert.AreEqual("sin umbral", perdida.Filas[1].Nota, "Sin nota: «sin umbral»");
            Assert.IsNull(perdida.Filas[1].ColorNota);
        }

        [TestMethod]
        public async Task Cargar_ProvisionalRotulado_NuncaComoNotaDefinitiva()
        {
            TableroKpiViewModel vm = CrearViewModel();
            await vm.CargarAsync(null);

            KpiTableroVista pedidoPerfecto = vm.Kpis[1];
            Assert.IsTrue(pedidoPerfecto.EsProvisional);
            StringAssert.StartsWith(pedidoPerfecto.Estado, "Provisional");
            FilaValorKpi je = pedidoPerfecto.Filas.Single();
            Assert.AreEqual("92,5 %", je.Valor);
            Assert.AreEqual("Bien (provisional)", je.Nota);
            Assert.AreEqual(ReglasTableroKpi.COLOR_PROVISIONAL, je.ColorNota, "Sin el color de una nota definitiva");
        }

        [TestMethod]
        public async Task Cargar_KpiSinFuente_EnsenaSuAviso()
        {
            TableroKpiViewModel vm = CrearViewModel();
            await vm.CargarAsync(null);

            KpiTableroVista sinFuente = vm.Kpis[2];
            Assert.AreEqual("Todavía no disponible.", sinFuente.Estado);
            Assert.IsFalse(sinFuente.HayFilas);
        }

        [TestMethod]
        public void EnCurso_SeRotulaEnCurso()
        {
            KpiTableroVista vista = TableroKpiViewModel.Vista(new KpiTableroModel
            {
                Kpi = "DiferenciasInventario", Nombre = "Diferencias de inventario", Unidad = "Euros", Disponible = true, EnCurso = true,
                DisponibleEl = new DateTime(2026, 12, 7),
                Valores = new List<ValorTableroModel> { new ValorTableroModel { TipoDueno = "Almacen", Dueno = "ALG", Valor = 10M, NotaProvisional = "POOR" } }
            });

            StringAssert.StartsWith(vista.Estado, "En curso");
            Assert.AreEqual("Mal (en curso)", vista.Filas[0].Nota);
            Assert.AreEqual(ReglasTableroKpi.COLOR_PROVISIONAL, vista.Filas[0].ColorNota);
        }

        [TestMethod]
        public void SemanaSinCerrarSinValores_DiceCuandoEstaraDisponible()
        {
            string? estado = ReglasTableroKpi.EstadoKpi(new KpiTableroModel
            {
                Kpi = "EntregasIncompletas", Disponible = true, Cerrada = false, DisponibleEl = new DateTime(2026, 12, 3)
            });

            Assert.AreEqual("Disponible el 03/12/2026.", estado);
        }

        [TestMethod]
        public void Valor_ConSuUnidad()
        {
            Assert.AreEqual("12,3 %", ReglasTableroKpi.Valor(12.34M, "Porcentaje"));
            Assert.AreEqual("1.235 €", ReglasTableroKpi.Valor(1234.5M, "Euros"));
            Assert.AreEqual("7 ud.", ReglasTableroKpi.Valor(7M, "Unidades"));
            Assert.AreEqual("sin valor", ReglasTableroKpi.Valor(null, "Euros"));
        }

        // ---------- Cambio de semana ----------

        [TestMethod]
        public async Task SemanaAnterior_PideLaDeAntes()
        {
            TableroKpiViewModel vm = CrearViewModel();
            await vm.CargarAsync(null);

            await vm.SemanaAnteriorCommand.ExecuteAsync(null);

            A.CallTo(() => _servicio.LeerTablero(new DateTime(2026, 11, 16))).MustHaveHappenedOnceExactly();
            Assert.AreEqual(new DateTime(2026, 11, 16), vm.Semana);
        }

        [TestMethod]
        public async Task SemanaSiguiente_HastaLaActualYNoMas()
        {
            TableroKpiViewModel vm = CrearViewModel();
            await vm.CargarAsync(null);
            Assert.IsTrue(vm.SemanaSiguienteCommand.CanExecute(null), "De la pasada se puede ir a la actual (en curso)");

            await vm.SemanaSiguienteCommand.ExecuteAsync(null);

            A.CallTo(() => _servicio.LeerTablero(HOY)).MustHaveHappenedOnceExactly();
            Assert.AreEqual(HOY, vm.Semana);
            Assert.IsFalse(vm.SemanaSiguienteCommand.CanExecute(null), "La API no da semanas que no han empezado");

            await vm.IrASemanaAsync(HOY.AddDays(7));
            A.CallTo(() => _servicio.LeerTablero(HOY.AddDays(7))).MustNotHaveHappened();
        }

        // ---------- Error de la API ----------

        [TestMethod]
        public async Task Error403_EnsenaElMensajeDeLaApi()
        {
            A.CallTo(() => _servicio.LeerTablero(A<DateTime?>._))
                .ThrowsAsync(new TableroKpiApiException("Solo Dirección e Informática pueden ver el tablero de todos.", HttpStatusCode.Forbidden));
            TableroKpiViewModel vm = CrearViewModel();

            await vm.CargarAsync(null);

            Assert.IsTrue(vm.HayError);
            Assert.AreEqual("Solo Dirección e Informática pueden ver el tablero de todos.", vm.MensajeError);
            Assert.AreEqual(0, vm.Kpis.Count);
            Assert.IsFalse(vm.EstaOcupado);
            Assert.AreEqual(SEMANA_PASADA, vm.Semana, "Aunque falle, se puede cambiar de semana");
        }

        [TestMethod]
        public async Task ErrorDeRed_ConElContextoDelante()
        {
            A.CallTo(() => _servicio.LeerTablero(A<DateTime?>._)).ThrowsAsync(new HttpRequestException("No se puede conectar"));
            TableroKpiViewModel vm = CrearViewModel();

            await vm.CargarAsync(null);

            Assert.AreEqual("No se ha podido leer el tablero de KPI: No se puede conectar", vm.MensajeError);
        }

        [TestMethod]
        public void ErrorDelServicio_TextoJsonSuelto_Objeto_YSinCuerpo()
        {
            Assert.AreEqual("Las tablas del tablero no existen: lance Scripts/Issue914t_CalidadTablero.sql.",
                TableroKpiService.Error(HttpStatusCode.ServiceUnavailable, "\"Las tablas del tablero no existen: lance Scripts/Issue914t_CalidadTablero.sql.\"", "x").Message);
            Assert.AreEqual("Esa semana todavía no ha empezado.",
                TableroKpiService.Error(HttpStatusCode.BadRequest, "{\"Message\":\"Esa semana todavía no ha empezado.\"}", "x").Message);
            Assert.AreEqual(TableroKpiService.MENSAJE_SIN_PERMISO, TableroKpiService.Error(HttpStatusCode.Forbidden, string.Empty, "x").Message);
            Assert.AreEqual(TableroKpiService.MENSAJE_NO_DISPONIBLE, TableroKpiService.Error(HttpStatusCode.ServiceUnavailable, "<html>", "x").Message);
            Assert.AreEqual(HttpStatusCode.Forbidden, TableroKpiService.Error(HttpStatusCode.Forbidden, null, "x").Estado);
        }

        [TestMethod]
        public void Urls()
        {
            Assert.AreEqual("Calidad/Tablero", TableroKpiService.UrlTablero(null));
            Assert.AreEqual("Calidad/Tablero?semana=2026-11-23", TableroKpiService.UrlTablero(SEMANA_PASADA));
            Assert.AreEqual("Calidad/Tablero/PedidoPerfecto/Semanas?semanas=12&tipoDueno=Vendedor&dueno=JE",
                TableroKpiService.UrlEvolucion("PedidoPerfecto", "Vendedor", " JE ", 12));
        }

        // ---------- Selección → evolución ----------

        private static EvolucionKpiModel Evolucion() => new EvolucionKpiModel
        {
            Kpi = "PedidoPerfecto", Nombre = "Pedido perfecto", Unidad = "Porcentaje", TipoDueno = "Vendedor", Dueno = "JE", Disponible = true,
            Semanas = Enumerable.Range(1, 14).Select(i => new SemanaKpiModel
            {
                Semana = new DateTime(2026, 11, 2).AddDays(-7 * (i - 1)),
                Valor = 80M + i,
                Nota = i == 1 ? "GOOD" : null
            }).ToList(),
            Provisionales = new List<SemanaProvisionalKpiModel>
            {
                new SemanaProvisionalKpiModel { Semana = new DateTime(2026, 11, 16), Valor = 90M, NotaProvisional = "FANTASTIC", CerradaEl = new DateTime(2026, 12, 14) },
                new SemanaProvisionalKpiModel { Semana = new DateTime(2026, 11, 9), Valor = 85M, CerradaEl = new DateTime(2026, 12, 7) }
            },
            Umbrales = new UmbralesKpiModel { CortePoorFair = 70M, CorteFairGood = 80M, CorteGoodFantastic = 90M, VigenteDesde = new DateTime(2000, 1, 3) }
        };

        [TestMethod]
        public async Task ElegirFila_CargaSuEvolucion()
        {
            A.CallTo(() => _servicio.LeerEvolucion(A<string>._, A<string?>._, A<string?>._, A<int>._)).Returns(Task.FromResult(Evolucion()));
            TableroKpiViewModel vm = CrearViewModel();
            await vm.CargarAsync(null);
            FilaValorKpi je = vm.Kpis[1].Filas[0];

            vm.FilaSeleccionada = je;
            await vm.CargarEvolucionAsync(je);

            A.CallTo(() => _servicio.LeerEvolucion("PedidoPerfecto", "Vendedor", "JE", 12)).MustHaveHappened();
            Assert.IsTrue(vm.HayEvolucion);
            StringAssert.Contains(vm.TituloEvolucion, "Pedido perfecto · Vendedor JE");
            Assert.AreEqual(12, vm.SemanasEvolucion.Count, "Las últimas 12 cerradas");
            Assert.AreEqual("02/11/2026", vm.SemanasEvolucion[0].TextoSemana, "De la más nueva a la más antigua");
            Assert.AreEqual("Bien", vm.SemanasEvolucion[0].Nota);
            Assert.AreEqual("81,0 %", vm.SemanasEvolucion[0].Valor);

            Assert.AreEqual(2, vm.ProvisionalesEvolucion.Count, "Las provisionales, aparte");
            Assert.AreEqual("09/11/2026", vm.ProvisionalesEvolucion[0].TextoSemana);
            Assert.AreEqual("sin umbral (provisional)", vm.ProvisionalesEvolucion[0].Nota);
            Assert.AreEqual("Excelente (provisional)", vm.ProvisionalesEvolucion[1].Nota);
            Assert.AreEqual(ReglasTableroKpi.COLOR_PROVISIONAL, vm.ProvisionalesEvolucion[1].ColorNota);
            StringAssert.Contains(vm.ProvisionalesEvolucion[1].Detalle, "Puede cambiar hasta el 14/12/2026");

            Assert.AreEqual("Cortes: Mal/Regular 70,0 % · Regular/Bien 80,0 % · Bien/Excelente 90,0 % (vigentes desde el 03/01/2000)", vm.UmbralesEvolucion);
        }

        [TestMethod]
        public async Task Evolucion_ConValorEnCurso_VaConLasProvisionalesRotulado()
        {
            EvolucionKpiModel evolucion = Evolucion();
            evolucion.Provisionales.Clear();
            evolucion.EnCurso = new ValorEnCursoKpiModel { Semana = HOY, HastaDia = HOY, Valor = 88M, NotaProvisional = "GOOD" };
            A.CallTo(() => _servicio.LeerEvolucion(A<string>._, A<string?>._, A<string?>._, A<int>._)).Returns(Task.FromResult(evolucion));
            TableroKpiViewModel vm = CrearViewModel();

            await vm.CargarEvolucionAsync(new FilaValorKpi { Kpi = "PedidoPerfecto", NombreKpi = "Pedido perfecto", TipoDueno = "Vendedor", Dueno = "JE" });

            Assert.AreEqual("Bien (en curso)", vm.ProvisionalesEvolucion.Single().Nota);
        }

        [TestMethod]
        public async Task Evolucion_SinUmbrales_LoDice()
        {
            EvolucionKpiModel evolucion = Evolucion();
            evolucion.Umbrales = null;
            A.CallTo(() => _servicio.LeerEvolucion(A<string>._, A<string?>._, A<string?>._, A<int>._)).Returns(Task.FromResult(evolucion));
            TableroKpiViewModel vm = CrearViewModel();

            await vm.CargarEvolucionAsync(new FilaValorKpi { Kpi = "PedidoPerfecto", TipoDueno = "Vendedor", Dueno = "JE" });

            Assert.AreEqual("Sin umbrales aprobados: las semanas salen sin nota.", vm.UmbralesEvolucion);
        }

        [TestMethod]
        public async Task Evolucion_ErrorDeLaApi_SeEnsenaSuMensaje()
        {
            A.CallTo(() => _servicio.LeerEvolucion(A<string>._, A<string?>._, A<string?>._, A<int>._))
                .ThrowsAsync(new TableroKpiApiException("Solo Dirección e Informática pueden ver los indicadores de otra persona.", HttpStatusCode.Forbidden));
            TableroKpiViewModel vm = CrearViewModel();

            await vm.CargarEvolucionAsync(new FilaValorKpi { Kpi = "PedidoPerfecto", TipoDueno = "Vendedor", Dueno = "JE" });

            Assert.IsTrue(vm.HayAvisoEvolucion);
            Assert.AreEqual("Solo Dirección e Informática pueden ver los indicadores de otra persona.", vm.AvisoEvolucion);
            Assert.AreEqual(0, vm.SemanasEvolucion.Count);
        }

        [TestMethod]
        public async Task CambiarDeSemana_QuitaLaEvolucionDeLaFilaAnterior()
        {
            A.CallTo(() => _servicio.LeerEvolucion(A<string>._, A<string?>._, A<string?>._, A<int>._)).Returns(Task.FromResult(Evolucion()));
            TableroKpiViewModel vm = CrearViewModel();
            await vm.CargarAsync(null);
            await vm.CargarEvolucionAsync(vm.Kpis[1].Filas[0]);
            Assert.IsTrue(vm.HayEvolucion);

            await vm.SemanaAnteriorCommand.ExecuteAsync(null);

            Assert.IsFalse(vm.HayEvolucion);
            Assert.IsNull(vm.FilaSeleccionada);
        }
    }
}

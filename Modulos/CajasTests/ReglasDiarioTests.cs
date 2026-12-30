using ControlesUsuario.Models;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Modulos.Cajas.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CajasTests
{
    /// <summary>Nesto#669: las reglas puras de la ventana «Diario contable».</summary>
    [TestClass]
    public class ReglasDiarioTests
    {
        internal static LineaDiarioItem Linea(int asiento, string cuenta, decimal debe, decimal haber, string? contrapartida = null, decimal iva = 0, int numeroOrden = 1)
            => new LineaDiarioItem(new LineaDiarioModel
            {
                NumeroOrden = numeroOrden, Asiento = asiento, TipoCuenta = "1", TipoApunte = "0", Cuenta = cuenta, Debe = debe, Haber = haber,
                Contrapartida = contrapartida, ImporteIva = iva, Fecha = new DateTime(2026, 1, 31), Concepto = "Alquiler", Delegacion = "ALG", Documento = "ALQ"
            });

        // ---- importes con operaciones

        [DataTestMethod]
        [DataRow("100+21", "121")]
        [DataRow("=100+21", "121")]
        [DataRow("1.234,56", "1234.56")]
        [DataRow("1.234", "1234")]
        [DataRow("12.5", "12.5")]
        [DataRow("1234,5 €", "1234.5")]
        [DataRow("100*1,21", "121")]
        [DataRow("(100-15)/3", "28.33")]
        [DataRow("100-20*2", "60")]
        [DataRow("-50", "-50")]
        [DataRow("1,234.56", "1234.56")]
        [DataRow("0,125", "0.13")]
        [DataRow("", "0")]
        public void Importe_Calcula(string texto, string esperado)
        {
            Assert.IsTrue(OperacionesImporte.TryCalcular(texto, out decimal importe));
            Assert.AreEqual(decimal.Parse(esperado, System.Globalization.CultureInfo.InvariantCulture), importe);
        }

        [DataTestMethod]
        [DataRow("cien")]
        [DataRow("100+")]
        [DataRow("10/0")]
        [DataRow("(10")]
        [DataRow("10)")]
        [DataRow("1,2,3")]
        public void Importe_LoQueNoSeEntiende(string texto) => Assert.IsFalse(OperacionesImporte.TryCalcular(texto, out _));

        // ---- la línea

        [TestMethod]
        public void Linea_DebeYHaberSeExcluyen()
        {
            LineaDiarioItem linea = Linea(1, "62700000", 100, 0);
            linea.HaberTexto = "50+5";
            Assert.AreEqual(0, linea.Debe);
            Assert.AreEqual(55, linea.Haber);
            linea.DebeTexto = "";
            Assert.AreEqual(55, linea.Haber, "Vaciar el otro no quita este");
            Assert.IsTrue(linea.Modificada);
        }

        [TestMethod]
        public void Linea_ImporteQueNoSeEntiende_SeQuedaLoQueHabiaYSeDice()
        {
            LineaDiarioItem linea = Linea(1, "62700000", 100, 0);
            linea.DebeTexto = "cien";
            Assert.AreEqual(100, linea.Debe);
            StringAssert.Contains(linea.Mensaje, "cien");
            Assert.AreEqual("✗", linea.Estado);
            linea.DebeTexto = "100";
            Assert.IsNull(linea.Mensaje);
        }

        [TestMethod]
        public void Linea_CambiarElTipoVaciaLaCuenta_YLaCuentaAbreviadaSeExpande()
        {
            LineaDiarioItem linea = Linea(1, "62700000", 100, 0);
            linea.TipoCuentaTexto = "2";
            Assert.AreEqual("2 Cliente", linea.TipoCuentaTexto);
            Assert.IsNull(linea.Cuenta);
            linea.Cuenta = "15191";
            Assert.AreEqual("15191", linea.Cuenta);
            linea.TipoCuentaTexto = "cuenta";
            linea.Cuenta = "572.13";
            Assert.AreEqual("57200013", linea.Cuenta);
            linea.TipoCuentaTexto = "9";
            Assert.AreEqual("1", linea.TipoCuenta);
            Assert.IsTrue(linea.TieneErrores);
        }

        [TestMethod]
        public void Linea_CambiarDeCliente_QuitaElContactoDelOtro()
        {
            LineaDiarioItem linea = Linea(1, "62700000", 100, 0);
            linea.TipoCuenta = "2";
            linea.Cuenta = "15191";
            linea.Contacto = "2";
            var avisos = new List<string>();
            linea.Cambiada += (l, p) => avisos.Add(p);
            linea.Cuenta = "31517";
            Assert.IsNull(linea.Contacto);
            CollectionAssert.AreEqual(new[] { "Cuenta" }, avisos);
        }

        // ---- cuadre y numeración

        [TestMethod]
        public void Descuadre_LaLineaConContrapartidaNoSuma_YElIvaSi()
        {
            var lineas = new List<LineaDiarioItem>
            {
                Linea(1, "62700000", 100, 0, iva: 21), Linea(1, "40000000", 0, 121),
                Linea(2, "57200013", 50, 0, contrapartida: "43000000"), Linea(3, "62700000", 10, 0), new LineaDiarioItem()
            };
            Assert.AreEqual(0, ReglasDiario.Descuadre(lineas, 1));
            Assert.AreEqual(0, ReglasDiario.Descuadre(lineas, 2));
            Assert.AreEqual(10, ReglasDiario.Descuadre(lineas, 3));
            Assert.IsTrue(ReglasDiario.Terminado(lineas, 2));
        }

        [TestMethod]
        public void SiguienteAsiento_LaPrimeraEl1_SinCuadrarElMismo_CuadradoElSiguiente()
        {
            var lineas = new List<LineaDiarioItem>();
            Assert.AreEqual(1, ReglasDiario.SiguienteAsiento(lineas, null));
            lineas.Add(Linea(1, "62700000", 100, 0));
            Assert.AreEqual(1, ReglasDiario.SiguienteAsiento(lineas, lineas[0]));
            lineas.Add(Linea(1, "57200013", 0, 100));
            Assert.AreEqual(2, ReglasDiario.SiguienteAsiento(lineas, lineas[1]));
            lineas.Insert(0, Linea(7, "57200013", 5, 0));
            Assert.AreEqual(8, ReglasDiario.SiguienteAsiento(lineas, lineas[2]), "Nunca uno que ya se está usando");
            var sinImporte = new List<LineaDiarioItem> { Linea(4, "62700000", 0, 0) };
            Assert.AreEqual(4, ReglasDiario.SiguienteAsiento(sinImporte, sinImporte[0]), "Recién empezado también suma cero");
        }

        [TestMethod]
        public void Heredar_LoDeLaAnterior_SinCuentaNiImportes()
        {
            LineaDiarioItem anterior = Linea(1, "62700000", 100, 0, contrapartida: "57200013");
            anterior.TipoApunte = "3";
            var nueva = new LineaDiarioItem();
            ReglasDiario.Heredar(nueva, anterior, 2);
            Assert.AreEqual((new DateTime(2026, 1, 31), "Alquiler", "ALG", "ALQ", 2, "0"), (nueva.Fecha!.Value, nueva.Concepto, nueva.Delegacion, nueva.Documento, nueva.Asiento!.Value, nueva.TipoApunte));
            Assert.AreEqual((null, null, 0m, 0m), (nueva.Cuenta, nueva.Contrapartida, nueva.Debe, nueva.Haber));
            Assert.IsTrue(nueva.EsBlanco, "Hasta que no se escribe en ella no cuenta");
        }

        [TestMethod]
        public void Cuadrar_PoneLoQueFaltaDondeFalta()
        {
            var lineas = new List<LineaDiarioItem> { Linea(1, "62700000", 100, 0, iva: 21), Linea(1, "57200013", 7, 0), Linea(2, "62700000", 999, 0) };
            Assert.IsNull(ReglasDiario.Cuadrar(lineas, lineas[1]));
            Assert.AreEqual((0m, 121m), (lineas[1].Debe, lineas[1].Haber));

            var alReves = new List<LineaDiarioItem> { Linea(1, "70000000", 0, 30), Linea(1, "57200013", 0, 0) };
            Assert.IsNull(ReglasDiario.Cuadrar(alReves, alReves[1]));
            Assert.AreEqual((30m, 0m), (alReves[1].Debe, alReves[1].Haber));

            Assert.IsNotNull(ReglasDiario.Cuadrar(lineas, lineas[2]), "Es la única de su asiento");
            Assert.AreEqual(999, lineas[2].Debe);
            Assert.IsNotNull(ReglasDiario.Cuadrar(lineas, Linea(1, "57200013", 5, 0, contrapartida: "62700000")));
        }

        // ---- repetir

        [TestMethod]
        public void Repetir_CadaMes_DesdeLaFechaOriginal()
        {
            var asiento = new List<LineaDiarioItem> { Linea(3, "62100000", 100, 0), Linea(3, "57200013", 0, 100) };
            asiento[0].Liquidado = 55;
            List<LineaDiarioItem> copias = ReglasDiario.Repetir(asiento, new PeticionRepetirAsiento { Veces = 3 }, 8);
            Assert.AreEqual(6, copias.Count);
            CollectionAssert.AreEqual(new[] { 8, 8, 9, 9, 10, 10 }, copias.Select(c => c.Asiento!.Value).ToList());
            CollectionAssert.AreEqual(new[] { "28/02/2026", "31/03/2026", "30/04/2026" }, copias.Where((c, i) => i % 2 == 0).Select(c => c.FechaTexto).ToList());
            Assert.IsTrue(copias.All(c => c.NumeroOrden == 0 && !c.EsBlanco && c.Liquidado == null));
            Assert.AreEqual(100, copias[0].Debe);
        }

        [TestMethod]
        public void Repetir_CadaXDias_ConImportesVacios()
        {
            List<LineaDiarioItem> copias = ReglasDiario.Repetir(new[] { Linea(1, "62100000", 100, 0) },
                new PeticionRepetirAsiento { Veces = 2, Cada = 15, EnMeses = false, ImportesVacios = true }, 2);
            CollectionAssert.AreEqual(new[] { "15/02/2026", "02/03/2026" }, copias.Select(c => c.FechaTexto).ToList());
            Assert.IsTrue(copias.All(c => c.Debe == 0 && c.Haber == 0));
        }

        [TestMethod]
        public void Repetir_NiCeroNiDemasiadas()
        {
            Assert.IsNotNull(ReglasDiario.MotivoNoRepetir(new PeticionRepetirAsiento { Veces = 0 }));
            Assert.IsNotNull(ReglasDiario.MotivoNoRepetir(new PeticionRepetirAsiento { Veces = 61 }));
            Assert.IsNotNull(ReglasDiario.MotivoNoRepetir(new PeticionRepetirAsiento { Cada = 0 }));
            Assert.IsNull(ReglasDiario.MotivoNoRepetir(new PeticionRepetirAsiento()));
        }

        // ---- copiar y pegar

        [TestMethod]
        public void Campos_ClavesYCabecerasSinRepetir()
        {
            Assert.AreEqual(CamposDiario.Todos.Count, CamposDiario.Todos.Select(c => c.Clave).Distinct().Count());
            foreach (CampoDiario campo in CamposDiario.Todos)
            {
                Assert.AreSame(campo, CamposDiario.PorCabecera(campo.Cabecera), campo.Cabecera);
                Assert.AreSame(campo, CamposDiario.PorCabecera(campo.Clave), campo.Clave);
            }
            Assert.AreEqual("CentroCoste", CamposDiario.PorCabecera(" CENTRO DE COSTE ")!.Clave);
            Assert.AreEqual("Cuenta", CamposDiario.PorCabecera("Nº Cuenta")!.Clave);
        }

        [TestMethod]
        public void CopiarYPegar_SaleLoMismo_ConOtroNumeroDeAsientoSiYaExiste()
        {
            LineaDiarioItem una = Linea(1, "62700000", 1234.5m, 0), otra = Linea(1, "57200013", 0, 1234.5m);
            una.Vendedor = "NV"; // columna que no está a la vista
            string texto = CamposDiario.TextoParaCopiar(new[] { una, otra }, new[] { "Asiento", "Fecha", "TipoCuenta", "Cuenta", "Nombre", "Concepto", "Debe", "Haber", "Documento", "Delegacion" });
            StringAssert.StartsWith(texto, "Asiento\tFecha\tTipo de cuenta\tCuenta\tConcepto\tDebe\t");
            StringAssert.Contains(texto, "Vendedor");

            ResultadoPegadoDiario pegado = PegadoDiario.Interpretar(texto, new[] { una, otra }, Array.Empty<string>());
            Assert.IsTrue(pegado.ConCabeceras);
            Assert.IsTrue(pegado.SePuedePegar, string.Join("|", pegado.Filas.Select(f => f.TextoErrores)));
            Assert.AreEqual(0, pegado.Avisos.Count);
            Assert.AreEqual((2, "62700000", 1234.5m, "NV", "ALQ"), (pegado.Filas[0].Linea.Asiento!.Value, pegado.Filas[0].Linea.Cuenta, pegado.Filas[0].Linea.Debe, pegado.Filas[0].Linea.Vendedor, pegado.Filas[0].Linea.Documento));
            Assert.AreEqual((2, 1234.5m), (pegado.Filas[1].Linea.Asiento!.Value, pegado.Filas[1].Linea.Haber));
        }

        [TestMethod]
        public void Pegar_ConCabeceras_EnCualquierOrden_YLasQueFaltanSeHeredan()
        {
            string texto = "Haber\tCuenta\tDebe\tNombre\tColor\r\n\t62700000\t1.234,56\tPublicidad\tRojo\r\n1.234,56\t572.13\t\t\t\r\n10\t62700000\t\t\t\r\n";
            ResultadoPegadoDiario pegado = PegadoDiario.Interpretar(texto, new[] { Linea(4, "60000000", 1, 0, contrapartida: "57200013") }, Array.Empty<string>());
            Assert.IsTrue(pegado.SePuedePegar);
            CollectionAssert.AreEqual(new[] { 5, 5, 6 }, pegado.Filas.Select(f => f.Linea.Asiento!.Value).ToList(), "Sin columna de asiento, se numeran como al escribirlas");
            Assert.AreEqual("57200013", pegado.Filas[1].Linea.Cuenta);
            Assert.AreEqual("31/01/2026", pegado.Filas[2].Linea.FechaTexto);
            Assert.AreEqual("Alquiler", pegado.Filas[2].Linea.Concepto);
            Assert.AreEqual(1, pegado.Avisos.Count, "«Color» no se reconoce; el nombre sí, pero lo pone el programa");
            StringAssert.Contains(pegado.Avisos[0], "Color");
        }

        [TestMethod]
        public void Pegar_SinCabeceras_PorPosicionDesdeLaCelda()
        {
            ResultadoPegadoDiario pegado = PegadoDiario.Interpretar("62700000\t\tAnuncio\t100\r\n57200013\t\tAnuncio\t\t100", Array.Empty<LineaDiarioItem>(),
                new[] { "Cuenta", "Contacto", "Concepto", "Debe", "Haber", "Documento" });
            Assert.IsFalse(pegado.ConCabeceras);
            Assert.IsTrue(pegado.SePuedePegar);
            Assert.AreEqual((1, "Anuncio", 100m), (pegado.Filas[0].Linea.Asiento!.Value, pegado.Filas[0].Linea.Concepto, pegado.Filas[0].Linea.Debe));
            Assert.AreEqual(100, pegado.Filas[1].Linea.Haber);
        }

        [TestMethod]
        public void Pegar_LoQueEstaMal_SeDiceYNoSePuedePegar()
        {
            string texto = "Cuenta\tDebe\tHaber\tFecha\tDelegación\n62700000\t10\t10\t31/01/2026\tALG\n\t10\t\t31/02/2026\tALGETE\n62700000\tdiez\t\t\t";
            ResultadoPegadoDiario pegado = PegadoDiario.Interpretar(texto, Array.Empty<LineaDiarioItem>(), Array.Empty<string>());
            Assert.IsFalse(pegado.SePuedePegar);
            StringAssert.Contains(pegado.Filas[0].TextoErrores, "a la vez");
            StringAssert.Contains(pegado.Filas[1].TextoErrores, "Falta la cuenta");
            StringAssert.Contains(pegado.Filas[1].TextoErrores, "31/02/2026");
            StringAssert.Contains(pegado.Filas[1].TextoErrores, "ALGETE");
            StringAssert.Contains(pegado.Filas[2].TextoErrores, "diez");
            Assert.AreEqual(3, pegado.Filas[1].Fila, "La fila de lo copiado, contando la cabecera");
        }

        [TestMethod]
        public void Pegar_MasColumnasDeLasQueHay_EsUnError()
        {
            ResultadoPegadoDiario pegado = PegadoDiario.Interpretar("62700000\t10\tsobra", Array.Empty<LineaDiarioItem>(), new[] { "Cuenta", "Debe" });
            Assert.IsFalse(pegado.SePuedePegar);
        }

        [TestMethod]
        public void Pegar_LosAsientosQueNoExistenSeRespetan()
        {
            ResultadoPegadoDiario pegado = PegadoDiario.Interpretar("Asiento\tCuenta\tDebe\n5\t62700000\t1\n6\t62700000\t1", new[] { Linea(1, "62700000", 1, 0) }, Array.Empty<string>());
            CollectionAssert.AreEqual(new[] { 5, 6 }, pegado.Filas.Select(f => f.Linea.Asiento!.Value).ToList());
        }

        [TestMethod]
        public void Separar_CeldasConComillasYSaltosDeLinea()
        {
            List<List<string>> filas = PegadoDiario.Separar("a\t\"dos\r\nlíneas \"\"x\"\"\"\tc\r\n\"La Perla\" SL\t2\r\n");
            Assert.AreEqual(2, filas.Count);
            StringAssert.StartsWith(filas[0][1], "dos");
            StringAssert.EndsWith(filas[0][1], "líneas \"x\"");
            Assert.AreEqual("c", filas[0][2]);
            Assert.AreEqual("\"La Perla\" SL", filas[1][0]);
        }

        [TestMethod]
        public void SonFilas_UnaCeldaNoLoEs()
        {
            Assert.IsFalse(PegadoDiario.SonFilas("62700000\r\n"));
            Assert.IsTrue(PegadoDiario.SonFilas("a\tb"));
            Assert.IsTrue(PegadoDiario.SonFilas("a\r\nb"));
            Assert.IsFalse(PegadoDiario.SonFilas(null));
        }

        // ---- los campos enlazados

        internal static readonly CatalogoCodigosMaestros CODIGOS = new CatalogoCodigosMaestros(new Dictionary<string, IReadOnlyList<CodigoMaestro>>
        {
            ["CentroCoste"] = new[] { new CodigoMaestro { Codigo = "CA", Rellena = new Dictionary<string, string> { ["Delegacion"] = "ALG", ["Departamento"] = "ADM" } } },
            ["Delegacion"] = new[] { new CodigoMaestro { Codigo = "ALG" }, new CodigoMaestro { Codigo = "REI" } },
            ["Departamento"] = new[] { new CodigoMaestro { Codigo = "ADM" }, new CodigoMaestro { Codigo = "TIE" } }
        });

        [TestMethod]
        public void Pegar_LosCodigosQuedanComoEnSuTabla_YElCentroRellenaSoloLoQueVieneVacio()
        {
            string texto = "Cuenta\tDebe\tCentro de coste\tDelegación\n62700000\t1\tca\t\n62700000\t1\tca\trei\n62700000\t1\tzz\t";
            LineaDiarioItem anterior = Linea(1, "62700000", 1, 0);
            anterior.Delegacion = "REI";
            anterior.Departamento = "TIE";
            ResultadoPegadoDiario pegado = PegadoDiario.Interpretar(texto, new[] { anterior }, Array.Empty<string>(), CODIGOS);
            Assert.IsTrue(pegado.SePuedePegar);
            CollectionAssert.AreEqual(new[] { "CA|ALG|ADM", "CA|REI|ADM" },
                pegado.Filas.Take(2).Select(f => $"{f.Linea.CentroCoste}|{f.Linea.Delegacion}|{f.Linea.Departamento}").ToList());
            Assert.AreEqual("zz", pegado.Filas[2].Linea.CentroCoste);
            Assert.AreEqual("No existe el código «zz» de centro de coste.", pegado.Avisos.Single());
        }

        [TestMethod]
        public void Pegar_SinCabeceras_ElCentroDeCosteVaDelanteDeLaDelegacion()
        {
            List<string> claves = CamposDiario.Todos.Select(c => c.Clave).ToList();
            ResultadoPegadoDiario pegado = PegadoDiario.Interpretar("CA\tREI\tTIE\r\nCA\t\t", new[] { Linea(1, "62700000", 1, 0) }, claves.Skip(claves.IndexOf("CentroCoste")));
            Assert.AreEqual("CA|REI|TIE", $"{pegado.Filas[0].Linea.CentroCoste}|{pegado.Filas[0].Linea.Delegacion}|{pegado.Filas[0].Linea.Departamento}");
        }

        [TestMethod]
        public void Codigo_QueNoExiste_SeMarcaYNoImpide_YSeVaAlCambiarlo()
        {
            LineaDiarioItem linea = Linea(1, "62700000", 1, 0);
            linea.CentroCoste = "zz";
            linea.AplicarCodigoMaestro(CamposDiario.Resolver(CODIGOS, linea, "CentroCoste"));
            Assert.IsTrue(linea.TieneErrores);
            StringAssert.Contains(linea.Mensaje, "«zz»");
            linea.CentroCoste = "ca";
            Assert.IsNull(linea.AvisoCodigos);
            linea.CodigoMaestroCommand.Execute(CamposDiario.Resolver(CODIGOS, linea, "CentroCoste"));
            Assert.AreEqual("CA|ALG|ADM", $"{linea.CentroCoste}|{linea.Delegacion}|{linea.Departamento}");
            Assert.IsTrue(CamposDiario.Enlazados.All(c => CamposDiario.PorClave(c) != null));
        }
    }
}

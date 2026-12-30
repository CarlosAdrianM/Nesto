using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Menu;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Nesto.Infrastructure.Tests
{
    /// <summary>
    /// Sugerencia 1759 (Laura, Carlos 22/12/26): entradas favoritas del menú lateral, por usuario en NavegacionLateralFavoritos.
    /// Se guarda la huella de la CLAVE (no el texto), en el orden en que se fijaron; lo que ya no existe o no se puede usar no se
    /// pinta, y sin el parámetro no hay favoritos ni se ofrece marcarlos.
    /// </summary>
    [TestClass]
    public class FavoritosMenuTests
    {
        private sealed class Montaje
        {
            public ElementoMenu Plantilla;
            public ElementoMenu PedidosCanales;
            public ElementoMenu Bancos;
            public MapaMenuPorRolTests.ComandoDePrueba ComandoBancos = new MapaMenuPorRolTests.ComandoDePrueba();
            public List<string> Guardados = new List<string>();
            public List<string> Errores = new List<string>();
            public List<ElementoMenu> Candidatos;
        }

        private static Montaje Montar()
        {
            var m = new Montaje();
            m.Plantilla = new ElementoMenu(MapaMenuPorRol.Clave("Clientes", "Ventas", "Plantilla")) { Titulo = "Plantilla", Comando = new MapaMenuPorRolTests.ComandoDePrueba() };
            m.PedidosCanales = new ElementoMenu(MapaMenuPorRol.Clave("Herramientas", "Canales Externos", "Pedidos")) { Titulo = "Pedidos", Comando = new MapaMenuPorRolTests.ComandoDePrueba() };
            m.Bancos = new ElementoMenu(MapaMenuPorRol.Clave("Contabilidad", "Cajas", "Bancos")) { Titulo = "Bancos", Comando = m.ComandoBancos };
            CatalogoMenu catalogo = CatalogoMenu.Construir(new ElementoMenuBase[] { m.Plantilla, m.PedidosCanales, m.Bancos }, null);
            m.Candidatos = FiltroCatalogoMenu.Candidatos(catalogo).Select(c => c.Elemento).ToList();
            return m;
        }

        private static FavoritosMenu Crear(Montaje m, string valor)
        {
            var favoritos = new FavoritosMenu(() => valor, m.Guardados.Add, (ex, contexto) => m.Errores.Add(contexto));
            favoritos.Cargar(m.Candidatos);
            return favoritos;
        }

        // ── La regla del valor ───────────────────────────────────────────────────────────────────────────────────────────

        [TestMethod]
        public void Huella_EsEstableYDeSeisCaracteresHexadecimales()
        {
            string clave = MapaMenuPorRol.Clave("Herramientas", "Canales Externos", "Pedidos");

            string huella = FavoritosMenu.Huella(clave);

            Assert.AreEqual(FavoritosMenu.LONGITUD_HUELLA, huella.Length);
            Assert.IsTrue(huella.All(c => "0123456789abcdef".Contains(c)), huella);
            Assert.AreEqual(huella, FavoritosMenu.Huella(clave), "Siempre la misma");
            Assert.AreNotEqual(huella, FavoritosMenu.Huella(MapaMenuPorRol.Clave("Proveedores", "Pedidos", "Pedidos")),
                "Mismo texto «Pedidos», otra clave: otra huella");
        }

        /// <summary>Nesto#669: «Diario» pasó a llamarse «Diario contable»; quien la tenía de favorita no la pierde.</summary>
        [TestMethod]
        public void Cargar_UnaEntradaQueHaCambiadoDeNombre_SigueSiendoFavorita()
        {
            var diario = new ElementoMenu(MapaMenuPorRol.Clave("Contabilidad", "Diario contable", "Diario contable")) { Titulo = "Diario contable", Comando = new MapaMenuPorRolTests.ComandoDePrueba() };
            var favoritos = new FavoritosMenu(() => FavoritosMenu.Huella("Contabilidad › Diario › Diario"), v => { });
            favoritos.Cargar(new[] { diario });
            Assert.AreSame(diario, favoritos.Elementos.Single());
        }

        [TestMethod]
        public void Huella_ValorConocido_NoCambiaEntreVersiones()
        {
            // Si cambia el cálculo, los favoritos guardados de todos los usuarios dejarían de casar: esta prueba lo impide
            Assert.AreEqual(FavoritosMenu.Huella("Herramientas › Canales Externos › Pedidos"),
                FavoritosMenu.Huella(MapaMenuPorRol.Clave("Herramientas", "Canales Externos", "Pedidos")));
            Assert.AreEqual("0c29c8", FavoritosMenu.Huella("a"), "FNV-1a de «a» = e40c292c, plegado a 24 bits: 0c292c ^ e4");
        }

        [TestMethod]
        public void Huella_NoSeRepiteEntreLasEntradasDelMapa()
        {
            List<IGrouping<string, string>> repetidas = MapaMenuPorRol.Destinos.Keys
                .GroupBy(FavoritosMenu.Huella)
                .Where(g => g.Count() > 1)
                .ToList();

            Assert.AreEqual(0, repetidas.Count, string.Join(" | ", repetidas.Select(g => g.Key + ": " + string.Join(", ", g))));
        }

        [TestMethod]
        public void Maximo_CabeEnLaColumnaValor()
        {
            string valor = FavoritosMenu.ComponerValor(Enumerable.Range(0, 30).Select(i => i.ToString("x6")));

            Assert.AreEqual(FavoritosMenu.MAXIMO, valor.Split(FavoritosMenu.SEPARADOR).Length, "Como mucho el máximo");
            Assert.IsTrue(valor.Length <= FavoritosMenu.LONGITUD_MAXIMA_VALOR, valor.Length.ToString());
        }

        [DataTestMethod]
        [DataRow(null, "")]
        [DataRow("", "")]
        [DataRow("   ", "")]
        [DataRow("abc123", "abc123")]
        [DataRow(" ABC123 ; 00ff00 ", "abc123;00ff00")]
        [DataRow("abc123;abc123;00ff00", "abc123;00ff00")]
        [DataRow("abc123;basura;12345;1234567;;zzzzzz;00ff00", "abc123;00ff00")]
        public void LeerValor_SinRepetidasNiBasuraYEnOrden(string valor, string esperado)
        {
            Assert.AreEqual(esperado, FavoritosMenu.ComponerValor(FavoritosMenu.LeerValor(valor)));
        }

        // ── El ViewModel ─────────────────────────────────────────────────────────────────────────────────────────────────

        [TestMethod]
        public void SinFavoritos_ElGrupoNoSePintaPeroSePuedeAnadir()
        {
            Montaje m = Montar();
            FavoritosMenu favoritos = Crear(m, string.Empty);

            Assert.IsTrue(favoritos.Disponible);
            Assert.IsFalse(favoritos.HayFavoritos);
            Assert.AreEqual(0, favoritos.Elementos.Count);
            Assert.IsTrue(favoritos.AlternarCommand.CanExecute(m.PedidosCanales));
            Assert.AreEqual(FavoritosMenu.TEXTO_ANADIR, favoritos.TextoAlternar(m.PedidosCanales));
        }

        [TestMethod]
        public void Anadir_VaAlFinalSeGuardaLaHuellaYNoElTexto()
        {
            Montaje m = Montar();
            FavoritosMenu favoritos = Crear(m, string.Empty);

            favoritos.AlternarCommand.Execute(m.PedidosCanales);
            favoritos.AlternarCommand.Execute(m.Plantilla);

            CollectionAssert.AreEqual(new[] { m.PedidosCanales, m.Plantilla }, favoritos.Elementos.ToList(), "En el orden en que se fijaron");
            Assert.IsTrue(favoritos.HayFavoritos);
            Assert.IsTrue(favoritos.EsFavorito(m.PedidosCanales));
            Assert.AreEqual(FavoritosMenu.TEXTO_QUITAR, favoritos.TextoAlternar(m.PedidosCanales));
            Assert.AreEqual(FavoritosMenu.Huella(m.PedidosCanales.Clave) + ";" + FavoritosMenu.Huella(m.Plantilla.Clave), m.Guardados.Last());
            Assert.IsFalse(m.Guardados.Last().Contains("Pedidos"), "Nunca el texto");
        }

        [TestMethod]
        public void Quitar_LaSacaYGuardaElResto()
        {
            Montaje m = Montar();
            string valor = FavoritosMenu.Huella(m.PedidosCanales.Clave) + ";" + FavoritosMenu.Huella(m.Plantilla.Clave);
            FavoritosMenu favoritos = Crear(m, valor);

            favoritos.Alternar(m.PedidosCanales);

            CollectionAssert.AreEqual(new[] { m.Plantilla }, favoritos.Elementos.ToList());
            Assert.AreEqual(FavoritosMenu.Huella(m.Plantilla.Clave), m.Guardados.Single());

            favoritos.Alternar(m.Plantilla);
            Assert.IsFalse(favoritos.HayFavoritos, "Sin ninguna, el grupo desaparece");
            Assert.AreEqual(string.Empty, m.Guardados.Last());
        }

        [TestMethod]
        public void AlCargar_ElOrdenEsElGuardado()
        {
            Montaje m = Montar();
            string valor = FavoritosMenu.Huella(m.Bancos.Clave) + ";" + FavoritosMenu.Huella(m.Plantilla.Clave);

            FavoritosMenu favoritos = Crear(m, valor);

            CollectionAssert.AreEqual(new[] { m.Bancos, m.Plantilla }, favoritos.Elementos.ToList());
            Assert.AreEqual(0, m.Guardados.Count, "Leer no guarda nada");
        }

        [TestMethod]
        public void EntradaQueYaNoExiste_NoSePintaNiRompeYSeConserva()
        {
            Montaje m = Montar();
            string desaparecida = FavoritosMenu.Huella(MapaMenuPorRol.Clave("Pestaña vieja", "Grupo", "Botón que ya no está"));
            FavoritosMenu favoritos = Crear(m, desaparecida + ";" + FavoritosMenu.Huella(m.Plantilla.Clave));

            CollectionAssert.AreEqual(new[] { m.Plantilla }, favoritos.Elementos.ToList());
            Assert.AreEqual(0, m.Errores.Count);

            favoritos.Alternar(m.Bancos);

            Assert.AreEqual(desaparecida + ";" + FavoritosMenu.Huella(m.Plantilla.Clave) + ";" + FavoritosMenu.Huella(m.Bancos.Clave),
                m.Guardados.Single(), "Se conserva por si vuelve");
        }

        [TestMethod]
        public void SinPermiso_NoSeMuestraYElGrupoSoloSiQuedaAlguna()
        {
            Montaje m = Montar();
            FavoritosMenu favoritos = Crear(m, FavoritosMenu.Huella(m.Bancos.Clave));
            Assert.IsTrue(favoritos.HayFavoritos);

            m.ComandoBancos.Cambiar(false); // pierde el permiso: Mostrar = false

            Assert.IsFalse(favoritos.HayFavoritos, "La única favorita no se puede usar: no hay grupo");
            CollectionAssert.Contains(favoritos.Elementos.ToList(), m.Bancos, "Sigue siendo favorita: el panel la oculta por Mostrar");

            m.ComandoBancos.Cambiar(true);
            Assert.IsTrue(favoritos.HayFavoritos);
        }

        [TestMethod]
        public void SinFilaDelParametro_NoHayFavoritosNiSeOfreceYLoRegistra()
        {
            Montaje m = Montar();
            var favoritos = new FavoritosMenu(() => throw new InvalidOperationException("No se puede leer el parámetro"), m.Guardados.Add,
                (ex, contexto) => m.Errores.Add(contexto));

            favoritos.Cargar(m.Candidatos);
            favoritos.Alternar(m.Plantilla);

            Assert.IsFalse(favoritos.Disponible);
            Assert.IsFalse(favoritos.HayFavoritos);
            Assert.IsFalse(favoritos.AlternarCommand.CanExecute(m.Plantilla));
            Assert.AreEqual(0, m.Guardados.Count, "No se intenta guardar");
            Assert.AreEqual(1, m.Errores.Count);
            StringAssert.Contains(m.Errores[0], "NavegacionLateralFavoritos");
        }

        [TestMethod]
        public void SinLectorNiGuardado_NoSeOfrece()
        {
            Montaje m = Montar();
            var favoritos = new FavoritosMenu();

            favoritos.Cargar(m.Candidatos);

            Assert.IsFalse(favoritos.Disponible);
            Assert.IsFalse(favoritos.AlternarCommand.CanExecute(m.Plantilla));
        }

        [TestMethod]
        public void ElGuardadoQueFalla_NoRompeYSeRegistra()
        {
            Montaje m = Montar();
            var errores = new List<string>();
            var favoritos = new FavoritosMenu(() => string.Empty, _ => throw new InvalidOperationException("Sin servidor"), (ex, c) => errores.Add(c));
            favoritos.Cargar(m.Candidatos);

            favoritos.Alternar(m.Plantilla);

            Assert.IsTrue(favoritos.EsFavorito(m.Plantilla), "En esta sesión se queda");
            Assert.AreEqual(1, errores.Count);
            StringAssert.Contains(errores[0], "guardar NavegacionLateralFavoritos");
        }

        [TestMethod]
        public void SeLeeUnaSolaVez()
        {
            Montaje m = Montar();
            int lecturas = 0;
            var favoritos = new FavoritosMenu(() => { lecturas++; return string.Empty; }, m.Guardados.Add);

            favoritos.Cargar(m.Candidatos);
            favoritos.Cargar(m.Candidatos);

            Assert.AreEqual(1, lecturas);
        }

        [TestMethod]
        public void EntradaQueNoEsDelMenu_NoSePuedeMarcar()
        {
            Montaje m = Montar();
            FavoritosMenu favoritos = Crear(m, string.Empty);
            var ajena = new ElementoMenu(MapaMenuPorRol.Clave("Otra", "Cosa", "Suelta")) { Comando = new MapaMenuPorRolTests.ComandoDePrueba() };

            Assert.IsFalse(favoritos.AlternarCommand.CanExecute(ajena));
            Assert.IsFalse(favoritos.AlternarCommand.CanExecute(null));
        }

        [TestMethod]
        public void ConElMaximo_NoSeAnadeMasPeroSeQuitaYLasDesaparecidasDejanSitio()
        {
            var elementos = Enumerable.Range(1, FavoritosMenu.MAXIMO + 1)
                .Select(i => new ElementoMenu(MapaMenuPorRol.Clave("Pestaña", "Grupo", "Botón " + i)) { Titulo = "Botón " + i, Comando = new MapaMenuPorRolTests.ComandoDePrueba() })
                .ToList();
            var guardados = new List<string>();
            var favoritos = new FavoritosMenu(() => string.Empty, guardados.Add);
            favoritos.Cargar(elementos);
            foreach (ElementoMenu elemento in elementos.Take(FavoritosMenu.MAXIMO))
            {
                favoritos.Alternar(elemento);
            }
            ElementoMenu sobra = elementos.Last();

            Assert.AreEqual(FavoritosMenu.MAXIMO, favoritos.Elementos.Count);
            Assert.IsFalse(favoritos.AlternarCommand.CanExecute(sobra));
            StringAssert.Contains(favoritos.TextoAlternar(sobra), FavoritosMenu.TEXTO_LLENO);
            Assert.IsTrue(favoritos.AlternarCommand.CanExecute(elementos[0]), "Quitar, siempre");

            // Si una de las guardadas desaparece del menú, deja su sitio
            favoritos.Cargar(elementos.Skip(1));
            Assert.IsTrue(favoritos.AlternarCommand.CanExecute(sobra));
            favoritos.Alternar(sobra);
            List<string> huellas = guardados.Last().Split(FavoritosMenu.SEPARADOR).ToList();
            Assert.AreEqual(FavoritosMenu.MAXIMO, huellas.Count);
            CollectionAssert.DoesNotContain(huellas, FavoritosMenu.Huella(elementos[0].Clave));
            Assert.AreEqual(FavoritosMenu.Huella(sobra.Clave), huellas.Last());
        }

        [TestMethod]
        public void Conmutador_LlevaLosFavoritosConSuParametro()
        {
            Montaje m = Montar();
            var conmutador = new ConmutadorNavegacionLateral(() => "1", leerFavoritos: () => FavoritosMenu.Huella(m.Plantilla.Clave),
                guardarFavoritos: m.Guardados.Add);

            conmutador.Favoritos.Cargar(m.Candidatos);

            CollectionAssert.AreEqual(new[] { m.Plantilla }, conmutador.Favoritos.Elementos.ToList());
            Assert.IsFalse(new ConmutadorNavegacionLateral(() => "1").Favoritos.Disponible, "Sin el parámetro, nada");
        }
    }
}

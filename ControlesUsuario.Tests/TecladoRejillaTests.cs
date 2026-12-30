using CommunityToolkit.Mvvm.Input;
using ControlesUsuario.Behaviors;
using ControlesUsuario.Models;
using ControlesUsuario.Services;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;

namespace ControlesUsuario.Tests
{
    /// <summary>Nesto#669: Intro pasa al siguiente campo (la decisión, pura, y la rejilla de verdad) y la casilla enlazada con su tabla.</summary>
    [TestClass]
    public class TecladoRejillaTests
    {
        // ---- la decisión

        // Columnas: 0 normal, 1 oculta, 2 de solo lectura, 3 normal, 4 oculta
        private static readonly ColumnaCelda[] COLUMNAS =
            { new ColumnaCelda(true, false), new ColumnaCelda(false, false), new ColumnaCelda(true, true), new ColumnaCelda(true, false), new ColumnaCelda(false, false) };

        [DataTestMethod]
        [DataRow(0, 0, false, 0, 3, DisplayName = "Salta las ocultas y las de solo lectura")]
        [DataRow(0, 3, false, 1, 0, DisplayName = "De la última, a la primera de la línea siguiente")]
        [DataRow(0, 2, false, 0, 3, DisplayName = "Desde una de solo lectura")]
        [DataRow(1, 3, true, 1, 0, DisplayName = "Hacia atrás")]
        [DataRow(1, 0, true, 0, 3, DisplayName = "Hacia atrás desde la primera, a la última de la línea anterior")]
        [DataRow(2, 3, false, -1, -1, DisplayName = "La última celda de la última línea: se queda")]
        [DataRow(0, 0, true, -1, -1, DisplayName = "La primera hacia atrás: se queda")]
        public void Siguiente(int fila, int columna, bool atras, int filaEsperada, int columnaEsperada)
        {
            (int, int)? esperada = filaEsperada < 0 ? ((int, int)?)null : (filaEsperada, columnaEsperada);
            Assert.AreEqual(esperada, NavegacionCeldas.Siguiente(fila, columna, COLUMNAS, 3, atras));
        }

        [TestMethod]
        public void Siguiente_SinColumnasEnLasQueEscribir_SeQueda()
            => Assert.IsNull(NavegacionCeldas.Siguiente(0, 0, new[] { new ColumnaCelda(true, true), new ColumnaCelda(false, false) }, 5));

        // ---- Mayús+> trae lo de la línea de encima

        [TestMethod]
        public void FilaDeLaQueCopiar_LaDeEncimaDeLasQueSeVen_NiEnLaPrimeraNiDondeNoSeEscribe()
        {
            Assert.AreEqual(1, NavegacionCeldas.FilaDeLaQueCopiar(2, COLUMNAS[0], i => true));
            Assert.AreEqual(0, NavegacionCeldas.FilaDeLaQueCopiar(2, COLUMNAS[0], i => i != 1), "La 1 está oculta");
            Assert.IsNull(NavegacionCeldas.FilaDeLaQueCopiar(0, COLUMNAS[0], i => true), "La primera línea");
            Assert.IsNull(NavegacionCeldas.FilaDeLaQueCopiar(2, COLUMNAS[1], i => true), "Oculta");
            Assert.IsNull(NavegacionCeldas.FilaDeLaQueCopiar(2, COLUMNAS[2], i => true), "Solo lectura");
        }

        [TestMethod]
        public void CopiarDeArriba_EscribeLoDeEncima_ConElCursorAlFinal_YSeGuardaAlSalir() => ConVentana(() =>
        {
            var filas = new ObservableCollection<Fila> { new Fila { A = "uno", Fija = "f", B = "b1" }, new Fila { A = "otra cosa", B = "b2" }, new Fila() };
            return (Rejilla(filas), rejilla =>
            {
                Ir(rejilla, 1, 0);
                Assert.IsTrue(TecladoRejilla.CopiarDeArriba(rejilla, Celda(rejilla)));
                var caja = (TextBox)Celda(rejilla).Content;
                Assert.AreEqual("uno|3|0", $"{caja.Text}|{caja.CaretIndex}|{caja.SelectionLength}");
                Assert.AreEqual("otra cosa", filas[1].A, "Hasta salir de la celda se puede deshacer con Escape");
                TecladoRejilla.Avanzar(rejilla, Celda(rejilla), false);
                _ = rejilla.CommitEdit(DataGridEditingUnit.Row, true);
                Assert.AreEqual("uno", filas[1].A);

                Ir(rejilla, 2, 2); // en blanco y ya escribiendo
                _ = rejilla.BeginEdit();
                ((TextBox)Celda(rejilla).Content).Text = "a medias";
                Assert.IsTrue(TecladoRejilla.CopiarDeArriba(rejilla, Celda(rejilla)));
                Assert.AreEqual("b2", ((TextBox)Celda(rejilla).Content).Text);
                _ = rejilla.CommitEdit(DataGridEditingUnit.Row, true);
                Assert.AreEqual("b2", filas[2].B);

                Ir(rejilla, 0, 0);
                Assert.IsFalse(TecladoRejilla.CopiarDeArriba(rejilla, Celda(rejilla)), "La primera");
                Ir(rejilla, 1, 1);
                Assert.IsFalse(TecladoRejilla.CopiarDeArriba(rejilla, Celda(rejilla)), "Solo lectura");
                Assert.IsNull(filas[1].Fija);
            });
        });

        [TestMethod]
        public void CopiarDeArriba_TambienUnaListaYUnaCasilla_YElImporteConSuFormato() => ConVentana(() =>
        {
            var filas = new ObservableCollection<Otra> { new Otra { Iva = "G21", Marca = true, Importe = 1234.5m }, new Otra { Iva = "R10" } };
            var tabla = new DataGrid { AutoGenerateColumns = false, ItemsSource = filas, CanUserAddRows = false };
            tabla.Columns.Add(new DataGridComboBoxColumn { SelectedValueBinding = new Binding("Iva"), SelectedValuePath = "Key", DisplayMemberPath = "Value",
                ItemsSource = new Dictionary<string, string> { ["G21"] = "21 %", ["R10"] = "10 %" } });
            tabla.Columns.Add(new DataGridCheckBoxColumn { Binding = new Binding("Marca") });
            tabla.Columns.Add(new DataGridTextColumn { Binding = new Binding("Importe") { StringFormat = "N2", ConverterCulture = new System.Globalization.CultureInfo("es-ES") } });
            return (tabla, rejilla =>
            {
                for (int i = 0; i < 3; i++)
                {
                    Ir(rejilla, 1, i);
                    Assert.IsTrue(TecladoRejilla.CopiarDeArriba(rejilla, Celda(rejilla)));
                    if (i == 2)
                    {
                        Assert.AreEqual("1.234,50", ((TextBox)Celda(rejilla).Content).Text);
                    }
                    _ = rejilla.CommitEdit(DataGridEditingUnit.Row, true);
                }
                Assert.AreEqual("G21|True|1234.5", FormattableString.Invariant($"{filas[1].Iva}|{filas[1].Marca}|{filas[1].Importe}").Replace("1234.50", "1234.5"));
            });
        });

        private static void Ir(DataGrid rejilla, int fila, int columna)
        {
            rejilla.CurrentCell = new DataGridCellInfo(rejilla.Items[fila], rejilla.Columns[columna]);
            rejilla.UpdateLayout();
        }

        public class Otra
        {
            public string Iva { get; set; }
            public bool Marca { get; set; }
            public decimal Importe { get; set; }
        }

        // ---- la rejilla

        public class Fila
        {
            public string A { get; set; }
            public string Fija { get; set; }
            public string B { get; set; }
            public string Oculta { get; set; }
            public string C { get; set; }
        }

        private static DataGrid Rejilla(ObservableCollection<Fila> filas, bool nuevas = false)
        {
            var rejilla = new DataGrid { AutoGenerateColumns = false, ItemsSource = filas, CanUserAddRows = nuevas, SelectionUnit = DataGridSelectionUnit.CellOrRowHeader };
            foreach (string campo in new[] { "A", "Fija", "B", "Oculta", "C" })
            {
                rejilla.Columns.Add(new DataGridTextColumn { Header = campo, Binding = new Binding(campo), IsReadOnly = campo == "Fija", Visibility = campo == "Oculta" ? Visibility.Collapsed : Visibility.Visible });
            }
            TecladoRejilla.SetIntroPasaAlSiguienteCampo(rejilla, true);
            return rejilla;
        }

        private static string Donde(DataGrid rejilla) => $"{rejilla.Items.IndexOf(rejilla.CurrentCell.Item)}{rejilla.CurrentCell.Column.Header}";

        private static DataGridCell Celda(DataGrid rejilla)
        {
            DependencyObject nodo = rejilla.CurrentCell.Column.GetCellContent(rejilla.CurrentCell.Item);
            while (!(nodo is DataGridCell))
            {
                nodo = System.Windows.Media.VisualTreeHelper.GetParent(nodo);
            }
            return (DataGridCell)nodo;
        }

        private static void Escribir(DataGrid rejilla, string texto)
        {
            Assert.IsTrue(Celda(rejilla).IsEditing, "Se sigue escribiendo en " + Donde(rejilla));
            ((TextBox)rejilla.CurrentCell.Column.GetCellContent(rejilla.CurrentCell.Item)).Text = texto;
        }

        /// <summary>Lo que hace el teclado: primero baja (Preview) y luego sube.</summary>
        private static void Pulsar(UIElement donde, Key tecla)
        {
            PresentationSource fuente = PresentationSource.FromVisual(donde);
            var previo = new KeyEventArgs(Keyboard.PrimaryDevice, fuente, 0, tecla) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            donde.RaiseEvent(previo);
            if (!previo.Handled)
            {
                donde.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, fuente, 0, tecla) { RoutedEvent = Keyboard.KeyDownEvent });
            }
        }

        private static void Intro(DataGrid rejilla) => Pulsar((UIElement)rejilla.CurrentCell.Column.GetCellContent(rejilla.CurrentCell.Item), Key.Enter);

        [TestMethod]
        public void Rejilla_EscribiendoConIntro_VaDeCampoEnCampo_YDeLineaEnLinea() => ConVentana(() =>
        {
            var filas = new ObservableCollection<Fila> { new Fila(), new Fila() };
            return (Rejilla(filas), rejilla =>
            {
                rejilla.CurrentCell = new DataGridCellInfo(filas[0], rejilla.Columns[0]);
                Assert.IsTrue(rejilla.BeginEdit());
                Escribir(rejilla, "1");
                Intro(rejilla);
                Assert.AreEqual("0B", Donde(rejilla));
                Escribir(rejilla, "2");
                Intro(rejilla);
                Assert.AreEqual("0C", Donde(rejilla));
                Escribir(rejilla, "3");
                Intro(rejilla);
                Assert.AreEqual("1A", Donde(rejilla));
                Assert.AreEqual("1|2|3", $"{filas[0].A}|{filas[0].B}|{filas[0].C}");
                Escribir(rejilla, "4");
                TecladoRejilla.Avanzar(rejilla, Celda(rejilla), true); // Mayús+Intro
                Assert.AreEqual(("0C", "4"), (Donde(rejilla), filas[1].A));
                Assert.AreEqual(1, rejilla.SelectedCells.Count);
            });
        });

        [TestMethod]
        public void Rejilla_SinEscribir_SoloSeMueve_YEnLaUltimaSeQueda() => ConVentana(() =>
        {
            var filas = new ObservableCollection<Fila> { new Fila() };
            return (Rejilla(filas), rejilla =>
            {
                rejilla.CurrentCell = new DataGridCellInfo(filas[0], rejilla.Columns[2]);
                Intro(rejilla);
                Assert.AreEqual(("0C", false), (Donde(rejilla), Celda(rejilla).IsEditing));
                Intro(rejilla);
                Assert.AreEqual("0C", Donde(rejilla));
            });
        });

        [TestMethod]
        public void Rejilla_QueAdmiteLineasNuevas_LaCrea() => ConVentana(() =>
        {
            var filas = new ObservableCollection<Fila> { new Fila() };
            return (Rejilla(filas, true), rejilla =>
            {
                rejilla.CurrentCell = new DataGridCellInfo(filas[0], rejilla.Columns[4]);
                Assert.IsTrue(rejilla.BeginEdit());
                Escribir(rejilla, "3");
                Intro(rejilla);
                Escribir(rejilla, "nueva");
                Intro(rejilla);
                Assert.AreEqual("1B", Donde(rejilla));
                Assert.IsTrue(rejilla.CommitEdit(DataGridEditingUnit.Row, true)); // hasta terminar la línea, WPF no pasa lo escrito
                Assert.AreEqual((2, "nueva"), (filas.Count, filas[1].A));
            });
        });

        [TestMethod]
        public void Rejilla_SinLaPropiedad_NoSeToca() => ConVentana(() =>
        {
            var filas = new ObservableCollection<Fila> { new Fila(), new Fila() };
            DataGrid nueva = Rejilla(filas);
            TecladoRejilla.SetIntroPasaAlSiguienteCampo(nueva, false);
            return (nueva, rejilla =>
            {
                rejilla.CurrentCell = new DataGridCellInfo(filas[0], rejilla.Columns[0]);
                Intro(rejilla);
                Assert.AreNotEqual("0B", Donde(rejilla));
            });
        });

        // ---- las listas

        private static readonly (string, string)[] OPCIONES =
            { ("ALC", "ALC - Alcobendas"), ("ALG", "ALG - Algete"), ("REI", "REI - Reina"), ("G21", "G21 (21 %)"), ("2", "Cuenta contable"), ("TEL", "TEL - Atención telefónica"), ("AT", "AT - Otra") };

        [DataTestMethod]
        [DataRow("alg", 1)]
        [DataRow("AL", 0, DisplayName = "El primer código que empieza así")]
        [DataRow("alge", 1, DisplayName = "Por la descripción")]
        [DataRow("at", 6, DisplayName = "El código exacto gana a la descripción")]
        [DataRow("atencion", 5, DisplayName = "Sin tildes")]
        [DataRow("cuenta c", 4)]
        [DataRow("2", 4)]
        [DataRow("zz", -1)]
        [DataRow(" ", -1)]
        [DataRow(null, -1)]
        public void Lista_Buscar(string tecleado, int esperada) => Assert.AreEqual(esperada, BusquedaEnLista.Buscar(tecleado, OPCIONES));

        public class Opcion
        {
            public string Codigo { get; set; }
            public string Texto { get; set; }
        }

        private static readonly List<Opcion> SEDES = OPCIONES.Take(3).Select(o => new Opcion { Codigo = o.Item1, Texto = o.Item2 }).ToList();

        /// <summary>A de texto, B de lista (DataGridComboBoxColumn) y C de lista en plantilla.</summary>
        private static DataGrid RejillaConListas(ObservableCollection<Fila> filas)
        {
            DataGrid rejilla = Rejilla(filas);
            rejilla.Columns.Clear();
            rejilla.Columns.Add(new DataGridTextColumn { Header = "A", Binding = new Binding("A") });
            var estilo = new Style(typeof(ComboBox));
            estilo.Setters.Add(new Setter(ListaConTeclado.ActivaProperty, true));
            rejilla.Columns.Add(new DataGridComboBoxColumn
            {
                Header = "B", ItemsSource = SEDES, SelectedValuePath = "Codigo", DisplayMemberPath = "Texto", EditingElementStyle = estilo,
                SelectedValueBinding = new Binding("B") { UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged }
            });
            var lista = new FrameworkElementFactory(typeof(ComboBox));
            lista.SetValue(ListaConTeclado.ActivaProperty, true);
            lista.SetValue(ItemsControl.ItemsSourceProperty, SEDES);
            lista.SetValue(ComboBox.SelectedValuePathProperty, "Codigo");
            lista.SetValue(ComboBox.DisplayMemberPathProperty, "Texto");
            lista.SetBinding(ComboBox.SelectedValueProperty, new Binding("C") { UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
            rejilla.Columns.Add(new DataGridTemplateColumn { Header = "C", CellTemplate = new DataTemplate { VisualTree = new FrameworkElementFactory(typeof(TextBlock)) }, CellEditingTemplate = new DataTemplate { VisualTree = lista } });
            return rejilla;
        }

        private static void Teclear(string texto)
        {
            foreach (char letra in texto)
            {
                var donde = (UIElement)Keyboard.FocusedElement;
                donde.RaiseEvent(new TextCompositionEventArgs(Keyboard.PrimaryDevice, new TextComposition(InputManager.Current, donde, letra.ToString())) { RoutedEvent = TextCompositionManager.PreviewTextInputEvent });
            }
        }

        private static void IntroEnElFoco() => Pulsar((UIElement)Keyboard.FocusedElement, Key.Enter);

        [TestMethod]
        public void Rejilla_LasListasSeRellenanTecleando_SinRaton() => ConVentana(() =>
        {
            var filas = new ObservableCollection<Fila> { new Fila(), new Fila() };
            return (RejillaConListas(filas), rejilla =>
            {
                rejilla.CurrentCell = new DataGridCellInfo(filas[0], rejilla.Columns[0]);
                Assert.IsTrue(rejilla.BeginEdit());
                Escribir(rejilla, "1");
                IntroEnElFoco();
                Assert.AreEqual("0B", Donde(rejilla));
                Teclear("alg");
                Assert.AreEqual("ALG", filas[0].B);
                IntroEnElFoco();
                Assert.AreEqual("0C", Donde(rejilla));
                Assert.IsInstanceOfType(Keyboard.FocusedElement, typeof(ComboBox), "En la plantilla también entra el foco");
                Teclear("rein");
                Assert.AreEqual("REI", filas[0].C);
                IntroEnElFoco();
                Assert.AreEqual("1A", Donde(rejilla));
                Assert.AreEqual("1|ALG|REI", $"{filas[0].A}|{filas[0].B}|{filas[0].C}");
            });
        });

        [DataTestMethod]
        [DataRow(1)]
        [DataRow(2)]
        public void Rejilla_TeclearSobreUnaCeldaDeLista_EmpiezaAEditarla(int columna) => ConVentana(() =>
        {
            var filas = new ObservableCollection<Fila> { new Fila { B = "ALC", C = "ALC" } };
            return (RejillaConListas(filas), rejilla =>
            {
                rejilla.CurrentCell = new DataGridCellInfo(filas[0], rejilla.Columns[columna]);
                _ = Celda(rejilla).Focus();
                Teclear("r");
                Assert.IsTrue(Celda(rejilla).IsEditing);
                Teclear("ei");
                Assert.AreEqual("REI", columna == 1 ? filas[0].B : filas[0].C);
            });
        });

        [DataTestMethod]
        [DataRow(1)]
        [DataRow(2)]
        public void Rejilla_IntroConLaListaAbierta_EligeYAvanzaUnaSolaCasilla(int columna) => ConVentana(() =>
        {
            var filas = new ObservableCollection<Fila> { new Fila(), new Fila() };
            return (RejillaConListas(filas), rejilla =>
            {
                rejilla.CurrentCell = new DataGridCellInfo(filas[0], rejilla.Columns[columna]);
                _ = Celda(rejilla).Focus();
                Assert.IsTrue(rejilla.BeginEdit());
                Vaciar();
                var lista = (ComboBox)Keyboard.FocusedElement;
                lista.IsDropDownOpen = true;
                Vaciar();
                Teclear("alg");
                Vaciar();
                IntroEnElFoco();
                Vaciar();
                Assert.IsFalse(lista.IsDropDownOpen);
                Assert.AreEqual(("ALG", columna == 1 ? "0C" : "1A"), (columna == 1 ? filas[0].B : filas[0].C, Donde(rejilla)));
            });
        });

        [TestMethod]
        public void Lista_LoQueNoExiste_NoDejaPasarAlPrimerIntro() => ConVentana(() =>
        {
            var filas = new ObservableCollection<Fila> { new Fila { B = "ALC" } };
            return (RejillaConListas(filas), rejilla =>
            {
                rejilla.CurrentCell = new DataGridCellInfo(filas[0], rejilla.Columns[1]);
                _ = Celda(rejilla).Focus();
                Assert.IsTrue(rejilla.BeginEdit());
                Teclear("xyz");
                IntroEnElFoco();
                Assert.AreEqual(("0B", "ALC"), (Donde(rejilla), filas[0].B));
                IntroEnElFoco();
                Assert.AreEqual("0C", Donde(rejilla), "El segundo ya sí: se queda lo que había");
            });
        });

        [TestMethod]
        public void Rejilla_ElRecuadroDeLaLinea_VaDespuesDeLaUltimaCelda_YVuelveALaLineaSiguiente()
        {
            var filas = new ObservableCollection<Fila> { new Fila(), new Fila() };
            StackPanel recuadro = null;
            ConVentana(() => (RejillaConListas(filas), rejilla =>
            {
                TecladoRejilla.SetRecuadroDeLaLinea(rejilla, recuadro);
                TextBox primera = (TextBox)recuadro.Children[0], ultima = (TextBox)recuadro.Children[2];
                rejilla.CurrentCell = new DataGridCellInfo(filas[0], rejilla.Columns[2]);
                _ = Celda(rejilla).Focus();
                Assert.IsTrue(rejilla.BeginEdit());
                IntroEnElFoco();
                Assert.IsTrue(primera.IsKeyboardFocused);
                IntroEnElFoco();
                Assert.IsTrue(ultima.IsKeyboardFocused, "El botón no es una casilla");
                IntroEnElFoco();
                Assert.AreEqual(("1A", true), (Donde(rejilla), Celda(rejilla).IsEditing));

                recuadro.IsEnabled = false;
                rejilla.CurrentCell = new DataGridCellInfo(filas[0], rejilla.Columns[2]);
                _ = Celda(rejilla).Focus();
                IntroEnElFoco();
                Assert.AreEqual("1A", Donde(rejilla), "Deshabilitado, no se pasa por él");
            }), () =>
            {
                recuadro = new StackPanel();
                _ = recuadro.Children.Add(new TextBox());
                _ = recuadro.Children.Add(new Button());
                _ = recuadro.Children.Add(new TextBox());
                return recuadro;
            });
        }

        // ---- la casilla enlazada

        private sealed class Codigos : IServicioCodigosMaestros
        {
            public CatalogoCodigosMaestros Leido { get; set; } = CodigosMaestrosTests.Catalogo();
            public TaskCompletionSource<CatalogoCodigosMaestros> Llegada { get; } = new TaskCompletionSource<CatalogoCodigosMaestros>();
            public CatalogoCodigosMaestros Catalogo(string empresa) => Leido;
            public Task<CatalogoCodigosMaestros> CargarAsync(string empresa, IEnumerable<string> campos) => Llegada.Task;
            public void Vaciar() { }
        }

        private static (T, List<ResultadoCodigoMaestro>) Casilla<T>(string texto) where T : Control, new()
        {
            var recibidos = new List<ResultadoCodigoMaestro>();
            var casilla = new T();
            casilla.SetValue(casilla is ComboBox ? ComboBox.TextProperty : TextBox.TextProperty, texto);
            CampoMaestro.SetCampo(casilla, "CentroCoste");
            CampoMaestro.SetEmpresa(casilla, "1");
            CampoMaestro.SetComando(casilla, new RelayCommand<ResultadoCodigoMaestro>(recibidos.Add));
            return (casilla, recibidos);
        }

        private static IDisposable Con(IServicioCodigosMaestros servicio)
        {
            IResolutorNesto resolutor = A.Fake<IResolutorNesto>();
            A.CallTo(() => resolutor.Resolver<IServicioCodigosMaestros>()).Returns(servicio);
            return Contenedor.Sustituir(resolutor);
        }

        [TestMethod]
        public void Casilla_AlSalir_QuedaComoEnLaTabla_YDiceLoQueRellena() => EnSta(() =>
        {
            using (Con(new Codigos()))
            {
                (TextBox casilla, List<ResultadoCodigoMaestro> recibidos) = Casilla<TextBox>("SO");
                CampoMaestro.Empezar(casilla);
                CampoMaestro.Confirmar(casilla);
                Assert.AreEqual(0, recibidos.Count, "Pasar por ella no rellena nada");
                casilla.Text = "ca";
                CampoMaestro.Confirmar(casilla);
                CampoMaestro.Confirmar(casilla);
                Assert.AreEqual("CA", casilla.Text);
                Assert.AreEqual("ALG", recibidos.Single().Rellena["Delegacion"], "Una sola vez, aunque se confirme con Intro y al perder el foco");
                casilla.Text = "Ca";
                CampoMaestro.Confirmar(casilla);
                Assert.AreEqual(("CA", 0), (casilla.Text, recibidos[1].Rellena.Count), "El mismo código: no se pisa lo que se cambió después");
                casilla.Text = "zz";
                CampoMaestro.Confirmar(casilla);
                Assert.AreEqual(("zz", false), (casilla.Text, recibidos[2].Encontrado));
            }
        });

        [TestMethod]
        public void Casilla_LosCodigosLleganDespues() => EnSta(() =>
        {
            var servicio = new Codigos { Leido = CatalogoCodigosMaestros.Vacio };
            using (Con(servicio))
            {
                (TextBox casilla, List<ResultadoCodigoMaestro> recibidos) = Casilla<TextBox>("");
                CampoMaestro.Empezar(casilla);
                casilla.Text = "ca";
                CampoMaestro.Confirmar(casilla);
                Assert.AreEqual(("ca", 0), (casilla.Text, recibidos.Count));
                servicio.Llegada.SetResult(CodigosMaestrosTests.Catalogo());
                Vaciar();
                Assert.AreEqual(("CA", 1), (casilla.Text, recibidos.Count));
            }
        });

        [TestMethod]
        public void Casilla_SinApiOSinContenedor_SeQuedaComoSeEscribe() => EnSta(() =>
        {
            var servicio = new Codigos { Leido = CatalogoCodigosMaestros.Vacio };
            servicio.Llegada.SetResult(CatalogoCodigosMaestros.Vacio);
            (ComboBox casilla, List<ResultadoCodigoMaestro> recibidos) = Casilla<ComboBox>("");
            foreach (IServicioCodigosMaestros s in new IServicioCodigosMaestros[] { servicio, null })
            {
                using (Con(s))
                {
                    CampoMaestro.Empezar(casilla);
                    casilla.Text += "ca";
                    CampoMaestro.Confirmar(casilla);
                    Vaciar();
                }
            }
            CampoMaestro.SetCampo(casilla, null);
            CampoMaestro.Confirmar(casilla);
            Assert.AreEqual(("caca", 0), (casilla.Text, recibidos.Count));
        });

        // ---- la ventana

        private static void Vaciar() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

        private static void ConVentana(Func<(DataGrid, Action<DataGrid>)> preparar, Func<UIElement> debajo = null) => EnSta(() =>
        {
            (DataGrid rejilla, Action<DataGrid> prueba) = preparar();
            var contenido = new DockPanel();
            if (debajo?.Invoke() is UIElement abajo)
            {
                DockPanel.SetDock(abajo, Dock.Bottom);
                _ = contenido.Children.Add(abajo);
            }
            _ = contenido.Children.Add(rejilla);
            var ventana = new Window { Content = contenido, Left = -5000, Top = -5000, Width = 800, Height = 300, ShowActivated = false, ShowInTaskbar = false };
            ventana.Show();
            try
            {
                Vaciar();
                prueba(rejilla);
            }
            finally
            {
                ventana.Close();
            }
        });

        private static void EnSta(Action accion)
        {
            Exception error = null;
            var hilo = new Thread(() =>
            {
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
                try { accion(); }
                catch (Exception ex) { error = ex; }
                finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
            });
            hilo.SetApartmentState(ApartmentState.STA);
            hilo.Start();
            hilo.Join();
            if (error != null)
            {
                throw new AssertFailedException(error.ToString(), error);
            }
        }
    }
}

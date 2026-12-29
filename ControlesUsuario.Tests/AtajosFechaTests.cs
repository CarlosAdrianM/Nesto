using ControlesUsuario.Behaviors;
using ControlesUsuario.Models;
using ControlesUsuario.Services;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xaml.Behaviors;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows;

namespace ControlesUsuario.Tests
{
    /// <summary>Nesto#669: los atajos al escribir una fecha y las búsquedas de clientes y proveedores para las celdas.</summary>
    [TestClass]
    public class AtajosFechaTests
    {
        private static readonly DateTime Hoy = new DateTime(2026, 12, 29);

        [DataTestMethod]
        [DataRow("D", "2026-12-29")]
        [DataRow("h", "2026-12-29")]
        [DataRow("+3", "2027-01-01")]
        [DataRow("-1", "2026-12-28")]
        [DataRow("+0", "2026-12-29")]
        [DataRow("15", "2026-12-15")]
        [DataRow("5", "2026-12-05")]
        [DataRow("1503", "2026-03-15")]
        [DataRow("150326", "2026-03-15")]
        [DataRow("15032027", "2027-03-15")]
        [DataRow(" 15/3 ", "2026-03-15")]
        [DataRow("31/01/2026", "2026-01-31")]
        [DataRow("1/2/26", "2026-02-01")]
        [DataRow("1-2-2026", "2026-02-01")]
        [DataRow("31/12/75", "2075-12-31")]
        [DataRow("31/01/2026 0:00:00", "2026-01-31")]
        public void TryInterpretar_LoQueSeEntiende(string texto, string esperada)
        {
            Assert.IsTrue(AtajosFecha.TryInterpretar(texto, Hoy.AddHours(13), out DateTime? fecha));
            Assert.AreEqual(DateTime.Parse(esperada), fecha);
        }

        [DataTestMethod]
        [DataRow("3102")] // 31 de febrero
        [DataRow("32")]
        [DataRow("0")]
        [DataRow("503")]
        [DataRow("15032")]
        [DataRow("+")]
        [DataRow("+tres")]
        [DataRow("ayer")]
        [DataRow("30/2")]
        [DataRow("30/02/2026")]
        public void TryInterpretar_LoQueNo(string texto) => Assert.IsFalse(AtajosFecha.TryInterpretar(texto, Hoy, out _));

        [TestMethod]
        public void TryInterpretar_Vacio_SinFecha()
        {
            Assert.IsTrue(AtajosFecha.TryInterpretar("  ", Hoy, out DateTime? fecha));
            Assert.IsNull(fecha);
        }

        [TestMethod]
        public void TryInterpretar_ElDia31EnUnMesDe30_NoSeAdivina()
            => Assert.IsFalse(AtajosFecha.TryInterpretar("31", new DateTime(2026, 11, 5), out _));

        [TestMethod]
        public void Behavior_EnUnTextBox_CambiaElAtajoPorLaFecha()
        {
            EnSTA(() =>
            {
                var caja = new TextBox();
                var behavior = new AtajosFechaBehavior { Hoy = () => Hoy };
                Interaction.GetBehaviors(caja).Add(behavior);

                caja.Text = "+3";
                behavior.Aplicar();
                Assert.AreEqual("01/01/2027", caja.Text);

                caja.Text = "nada";
                behavior.Aplicar();
                Assert.AreEqual("nada", caja.Text, "Lo que no se entiende se deja como está");

                Interaction.GetBehaviors(caja).Clear(); // al desmontar no lanza
            });
        }

        [TestMethod]
        public void Behavior_EnUnDatePicker_PoneLaFechaElegida()
        {
            EnSTA(() =>
            {
                var selector = new DatePicker();
                var behavior = new AtajosFechaBehavior { Hoy = () => Hoy };
                Interaction.GetBehaviors(selector).Add(behavior);
                behavior.Aplicar(); // todavía sin plantilla: no lanza
                var ventana = new Window { Content = selector, Left = -5000, Top = -5000, ShowActivated = false, ShowInTaskbar = false, Width = 200, Height = 100 };
                ventana.Show();
                try
                {
                    var caja = (TextBox)selector.Template.FindName("PART_TextBox", selector);
                    caja.Text = "1503";
                    behavior.Aplicar();
                    Assert.AreEqual(new DateTime(2026, 3, 15), selector.SelectedDate);
                    Assert.AreEqual(selector.Text, caja.Text);
                }
                finally
                {
                    ventana.Close();
                }
            });
        }

        [TestMethod]
        public void EnUnaColumnaDePlantilla_SeEmpiezaAEditarAlEscribir()
        {
            EnSTA(() =>
            {
                var columna = new DataGridTemplateColumn
                {
                    CellEditingTemplate = (DataTemplate)XamlReader.Parse("<DataTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                        "xmlns:i='http://schemas.microsoft.com/xaml/behaviors' xmlns:b='clr-namespace:ControlesUsuario.Behaviors;assembly=ControlesUsuario'>" +
                        "<TextBox><i:Interaction.Behaviors><b:AtajosFechaBehavior/></i:Interaction.Behaviors></TextBox></DataTemplate>")
                };
                Assert.IsTrue(EdicionCeldaConTeclado.TieneBehaviorDeEdicion(columna));
            });
        }

        [TestMethod]
        public async Task BuscarClientes_PorNombre_UnoPorCliente_YConUnNumeroNada()
        {
            var servicio = A.Fake<ISelectorClienteService>();
            A.CallTo(() => servicio.BuscarClientes("1", null, "perla")).Returns(new System.Collections.ObjectModel.ObservableCollection<ClienteDTO>
            {
                new ClienteDTO { cliente = "15191 ", contacto = "0", nombre = "LA PERLA " },
                new ClienteDTO { cliente = "15191 ", contacto = "1", nombre = "LA PERLA 2" },
                new ClienteDTO { cliente = "200", contacto = "0", nombre = "PERLAS" }
            });
            var busqueda = new ServicioBusquedaClientes(servicio);

            IList<AutocompleteItem> encontrados = await busqueda.BuscarSugerenciasAsync("perla", "1", 10);
            CollectionAssert.AreEqual(new[] { "15191", "200" }, encontrados.Select(e => e.Id).ToList());
            Assert.AreEqual("LA PERLA", encontrados[0].Texto);

            Assert.AreEqual(0, (await busqueda.BuscarSugerenciasAsync("15191", "1", 10)).Count);
            A.CallTo(servicio).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task BuscarProveedores_PorNombre()
        {
            var servicio = A.Fake<ISelectorProveedorService>();
            A.CallTo(() => servicio.BuscarProveedores("1", "meta")).Returns(new List<Nesto.Infrastructure.Contracts.IFiltrableItem>
            {
                new SelectorProveedorModel.ProveedorDTO { Proveedor = "1252", Nombre = "META" }
            });
            Assert.AreEqual("1252", (await new ServicioBusquedaProveedores(servicio).BuscarSugerenciasAsync("meta", "1", 10)).Single().Id);
        }

        private static void EnSTA(Action accion)
        {
            Exception error = null;
            var hilo = new Thread(() =>
            {
                try { accion(); }
                catch (Exception ex) { error = ex; }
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

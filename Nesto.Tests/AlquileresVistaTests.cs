using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Models.Alquileres;
using Nesto.Modules.Producto;
using Nesto.Modules.Producto.ViewModels;
using Nesto.ViewModels;
using Nesto.Views;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Nesto.Tests
{
    /// <summary>
    /// NestoAPI#913 (30/12/26): la ventana de Alquileres de verdad, con una fila con aviso y la pestaña «Pasar a inmovilizado». En su propio
    /// hilo, con una Application que solo tiene los recursos de Nesto y que se quita al terminar como en <see cref="ArranqueSombraTests"/>.
    /// </summary>
    [TestClass]
    public class AlquileresVistaTests
    {
        [TestMethod]
        public void Alquileres_FilaConAvisoPintada_YPasarAInmovilizadoSoloParaQuienPuede()
        {
            var salida = new List<string>();
            Exception error = null;
            var hilo = new Thread(() =>
            {
                try
                {
                    // Lo que sigue a un await, en este hilo
                    SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
                    typeof(System.Windows.Application).GetField("_resourceAssembly", BindingFlags.NonPublic | BindingFlags.Static)?.SetValue(null, typeof(MenuBarView).Assembly);
                    // No la de Nesto: con el dispatcher en marcha ejecutaría su OnStartup (arrancaría la aplicación entera)
                    var recursos = new ResourceDictionary { Source = new Uri("/" + typeof(MenuBarView).Assembly.GetName().Name + ";component/Dictionary.xaml", UriKind.Relative) };
                    new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }.Resources.MergedDictionaries.Add(recursos);
                    foreach (bool puede in new[] { true, false })
                    {
                        Mirar(puede, salida);
                    }
                }
                catch (Exception ex)
                {
                    error = ex;
                }
                finally
                {
                    const BindingFlags estatico = BindingFlags.NonPublic | BindingFlags.Static;
                    typeof(System.Windows.Application).GetField("_appInstance", estatico)?.SetValue(null, null);
                    typeof(System.Windows.Application).GetField("_appCreatedInThisAppDomain", estatico)?.SetValue(null, false);
                    Dispatcher.CurrentDispatcher.InvokeShutdown();
                }
            });
            hilo.IsBackground = true;
            hilo.SetApartmentState(ApartmentState.STA);
            hilo.Start();
            Assert.IsTrue(hilo.Join(TimeSpan.FromMinutes(1)), "La ventana no terminó de pintarse en un minuto");
            Assert.IsNull(error, error?.ToString());

            CollectionAssert.AreEqual(new[]
            {
                "1716 | #FFFFF8E1 | La misma serie (101266) figura en el inmovilizado 1828.", "1717 | (sin color) | ", "Visible",
                "1716 | #FFFFF8E1 | La misma serie (101266) figura en el inmovilizado 1828.", "1717 | (sin color) | ", "Collapsed"
            }, salida, string.Join(Environment.NewLine, salida));
        }

        private static void Mirar(bool puede, List<string> salida)
        {
            IServicioAparatos servicio = A.Fake<IServicioAparatos>();
            A.CallTo(() => servicio.PuedeCrearInmovilizado()).Returns(Task.FromResult(puede));
            IConfiguracion configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.servidorAPI).Returns("http://localhost/NestoAPI-pruebas/");
            var modelo = new AlquileresViewModel(A.Fake<IServicioDialogos>(), configuracion, A.Fake<IServicioAutenticacion>());
            var fila = new AlquilerModel { Empresa = "1", Número = 1716, Producto = "40252", NumeroSerie = "99236" };
            fila.PonerAvisos(new AvisosRegistroModel
            {
                Avisos = { new AvisoAparatoModel { Motivo = "SerieRepetidaEnInmovilizado", Texto = "La misma serie (101266) figura en el inmovilizado 1828." } }
            });
            modelo.AlquileresCollection = new ObservableCollection<AlquilerModel> { fila, new AlquilerModel { Empresa = "1", Número = 1717, Producto = "40252", NumeroSerie = "99237" } };
            var vista = new Nesto.Views.Alquileres(modelo, new HistoriaAparatoViewModel(servicio), new DescuadresAparatosViewModel(servicio),
                new PasarAInmovilizadoViewModel(servicio, A.Fake<IServicioDialogos>()));
            var ventana = new Window { Content = vista, Width = 1300, Height = 700, ShowInTaskbar = false, WindowStyle = WindowStyle.None, Left = -10000, Top = -10000 };
            ventana.Show();
            ((TabItem)vista.FindName("tabAlquiler")).IsSelected = true;
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            var rejilla = (DataGrid)vista.FindName("dgrRelacion");
            foreach (AlquilerModel elemento in rejilla.Items)
            {
                var linea = (DataGridRow)rejilla.ItemContainerGenerator.ContainerFromItem(elemento);
                string color = linea.Background?.ToString() == "#FFFFF8E1" ? "#FFFFF8E1" : "(sin color)";
                salida.Add($"{elemento.Número} | {color} | {linea.ToolTip}");
            }
            salida.Add(((TabItem)vista.FindName("tabPasarAInmovilizado")).Visibility.ToString());
            ventana.Close();
        }
    }
}

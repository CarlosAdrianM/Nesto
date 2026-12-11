using ControlesUsuario.Dialogs;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace ControlesUsuario.Tests.Dialogs
{
    /// <summary>
    /// ELMAH 10/12/26 (Alfredo, Nesto 1.10.75/76): «Un enlace TwoWay u OneWayToSource no puede funcionar en la propiedad de sólo
    /// lectura "Hoy"» (y "FechaMinima"). DisplayDateStart/DisplayDateEnd del DatePicker enlazan TwoWay por defecto y las dos
    /// propiedades del modelo tienen el set privado: los enlaces van con Mode=OneWay.
    /// </summary>
    [TestClass]
    public class DarPorEntregadoDialogVistaTests
    {
        [TestMethod]
        public void DarPorEntregadoDialog_ConSuModelo_EnlazaHoyYFechaMinimaSinError()
        {
            EjecutarEnSTA(() =>
            {
                var vista = new DarPorEntregadoDialog();
                var modelo = new DarPorEntregadoDialogViewModel();
                modelo.OnDialogOpened(new Nesto.Infrastructure.Contracts.ParametrosDialogo
                {
                    { DarPorEntregadoDialogViewModel.PARAMETRO_HOY, new DateTime(2026, 12, 10) },
                    { DarPorEntregadoDialogViewModel.PARAMETRO_FECHA_MINIMA, (DateTime?)new DateTime(2026, 12, 1) }
                });

                vista.DataContext = modelo;
                var ventana = new Window { Content = vista, ShowInTaskbar = false, WindowStyle = WindowStyle.None, Left = -10000, Top = -10000 };
                try
                {
                    ventana.Show();
                    Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

                    var fecha = (DatePicker)vista.FindName("FechaEntrega");
                    Assert.AreEqual(new DateTime(2026, 12, 10), fecha.DisplayDateEnd);
                    Assert.AreEqual(new DateTime(2026, 12, 1), fecha.DisplayDateStart);
                    Assert.AreEqual(new DateTime(2026, 12, 10), fecha.SelectedDate);
                }
                finally
                {
                    ventana.Close();
                }
            });
        }

        private static void EjecutarEnSTA(Action accion)
        {
            Exception error = null;
            var hilo = new Thread(() =>
            {
                try
                {
                    accion();
                }
                catch (Exception ex)
                {
                    error = ex;
                }
                finally
                {
                    Dispatcher.CurrentDispatcher.InvokeShutdown();
                }
            });
            hilo.SetApartmentState(ApartmentState.STA);
            hilo.Start();
            hilo.Join();
            if (error != null)
            {
                throw new AssertFailedException(error.Message, error);
            }
        }
    }
}

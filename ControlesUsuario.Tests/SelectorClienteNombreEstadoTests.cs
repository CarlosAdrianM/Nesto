using ControlesUsuario.Models;
using ControlesUsuario.Services;
using ControlesUsuario.ViewModels;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Newtonsoft.Json;
using System;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace ControlesUsuario.Tests
{
    /// <summary>
    /// Nesto#656 (sugerencia 1516 de Paloma, Carlos 30/11/26): en la lista del selector de clientes, el nombre del estado de cada
    /// dirección en pequeño y gris junto al número de cliente, sin aumentar la altura de la tarjeta; colapsado si la API no lo manda.
    /// </summary>
    [TestClass]
    public class SelectorClienteNombreEstadoTests
    {
        [TestMethod]
        public void ClienteDTO_LeeNombreEstadoDeLaApi()
        {
            var cliente = JsonConvert.DeserializeObject<ClienteDTO>("{\"cliente\":\"27120\",\"estado\":4,\"nombreEstado\":\"Escuela\"}");

            Assert.AreEqual("Escuela", cliente.nombreEstado);
            Assert.AreEqual("Escuela", cliente.NombreEstadoMostrar);
            Assert.IsTrue(cliente.TieneNombreEstado);
            Assert.AreEqual(4, cliente.estado, "El número del estado (el color del borde) no cambia");
        }

        [TestMethod]
        public void ClienteDTO_ConLaApiAntiguaOSinNombre_NoHayNada()
        {
            var apiAntigua = JsonConvert.DeserializeObject<ClienteDTO>("{\"cliente\":\"27120\",\"estado\":4}");
            Assert.IsNull(apiAntigua.nombreEstado);
            Assert.IsNull(apiAntigua.NombreEstadoMostrar);
            Assert.IsFalse(apiAntigua.TieneNombreEstado);

            var nulo = JsonConvert.DeserializeObject<ClienteDTO>("{\"cliente\":\"27120\",\"estado\":9,\"nombreEstado\":null}");
            Assert.IsFalse(nulo.TieneNombreEstado);

            var enBlanco = new ClienteDTO { nombreEstado = "   " };
            Assert.IsFalse(enBlanco.TieneNombreEstado);
            Assert.IsNull(enBlanco.NombreEstadoMostrar);
        }

        [TestMethod]
        public void ClienteDTO_RecortaElRellenoYNoMandaLasPropiedadesDePantalla()
        {
            var cliente = new ClienteDTO { cliente = "27120", nombreEstado = "Visita de comercial   " };

            Assert.AreEqual("Visita de comercial", cliente.NombreEstadoMostrar);
            string json = JsonConvert.SerializeObject(cliente);
            StringAssert.DoesNotMatch(json, new System.Text.RegularExpressions.Regex("NombreEstadoMostrar|TieneNombreEstado"));
        }

        [TestMethod]
        public void PlantillaDeLaLista_PintaElNombreEnPequenoYColapsaSinEl_SinCambiarLaAltura()
        {
            EnSta(() =>
            {
                var vm = new SelectorClienteViewModel(A.Fake<IConfiguracion>(), A.Fake<ISelectorClienteService>());
                var selector = new SelectorCliente(vm, A.Fake<IServicioNavegacion>());
                DataTemplate plantilla = selector.lstClientes.ItemTemplate;

                (FrameworkElement tarjeta, TextBlock estado) Pintar(ClienteDTO cliente)
                {
                    var raiz = (FrameworkElement)plantilla.LoadContent();
                    raiz.DataContext = cliente;
                    raiz.Measure(new Size(300, double.PositiveInfinity));
                    raiz.Arrange(new Rect(raiz.DesiredSize));
                    raiz.UpdateLayout();
                    return (raiz, Buscar(raiz, "txtNombreEstado"));
                }

                ClienteDTO Cliente(string nombreEstado) => new ClienteDTO
                {
                    empresa = "1", cliente = "27120", contacto = "1", nombre = "PELUQUERÍA ANA", direccion = "CALLE MAYOR, 3",
                    poblacion = "ALGETE", codigoPostal = "28110", provincia = "MADRID", estado = 4, nombreEstado = nombreEstado
                };

                var (conNombre, txtConNombre) = Pintar(Cliente("Escuela"));
                var (sinNombre, txtSinNombre) = Pintar(Cliente(null));

                Assert.IsNotNull(txtConNombre, "La plantilla tiene el texto del estado");
                Assert.AreEqual("Escuela", txtConNombre.Text);
                Assert.AreEqual(Visibility.Visible, txtConNombre.Visibility);
                Assert.IsTrue(txtConNombre.FontSize <= 10, "En pequeño");
                Assert.AreEqual(Visibility.Collapsed, txtSinNombre.Visibility, "Sin nombre (API antigua), colapsado");
                Assert.AreEqual(sinNombre.DesiredSize.Height, conNombre.DesiredSize.Height, 0.01, "No aumenta la altura de la tarjeta");
            });
        }

        private static TextBlock Buscar(DependencyObject raiz, string nombre)
        {
            if (raiz is TextBlock texto && texto.Name == nombre)
            {
                return texto;
            }
            foreach (object hijo in LogicalTreeHelper.GetChildren(raiz).OfType<DependencyObject>())
            {
                TextBlock encontrado = Buscar((DependencyObject)hijo, nombre);
                if (encontrado != null)
                {
                    return encontrado;
                }
            }
            return null;
        }

        private static void EnSta(Action prueba)
        {
            Exception error = null;
            var hilo = new Thread(() =>
            {
                try
                {
                    prueba();
                }
                catch (Exception ex)
                {
                    error = ex;
                }
            });
            hilo.SetApartmentState(ApartmentState.STA);
            hilo.Start();
            if (!hilo.Join(TimeSpan.FromSeconds(30)))
            {
                Assert.Fail("La prueba no ha terminado");
            }
            if (error != null)
            {
                throw new AssertFailedException(error.ToString(), error);
            }
        }
    }
}

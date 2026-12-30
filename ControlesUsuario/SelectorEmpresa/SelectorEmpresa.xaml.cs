using ControlesUsuario.Models;
using Nesto.Infrastructure.Contracts;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;

namespace ControlesUsuario
{
    /// <summary>
    /// Lógica de interacción para SelectorEmpresa.xaml
    /// </summary>
    public partial class SelectorEmpresa : UserControl, INotifyPropertyChanged
    {
        // Nesto#369: el HttpClient debe adjuntar el JWT para que el usuario salga en ELMAH.
        private readonly IClienteApiFactory _clienteApiFactory;

        public SelectorEmpresa()
        {
            InitializeComponent();
            GridPrincipal.DataContext = this;

            try
            {
                _clienteApiFactory = Contenedor.Actual.Resolver<IClienteApiFactory>();
            }
            catch
            {
                // Modo diseñador / sin contenedor: se usa el fallback en CrearClienteApi().
            }
        }

        // Nesto#369: usa la factoría (HttpClient con JWT) si hay contenedor; si no (diseñador),
        // cae al cliente sin token con la BaseAddress de Configuracion.
        private HttpClient CrearClienteApi()
        {
            return _clienteApiFactory != null
                ? _clienteApiFactory.Crear()
                : new HttpClient { BaseAddress = new Uri(Configuracion.servidorAPI) };
        }

        public event PropertyChangedEventHandler PropertyChanged;

        #region Dependency Properties

        /// <summary>
        /// Gets or sets the Configuracion para las llamadas a la API
        /// </summary>
        public IConfiguracion Configuracion
        {
            get { return (IConfiguracion)GetValue(ConfiguracionProperty); }
            set
            {
                SetValue(ConfiguracionProperty, value);
            }
        }

        /// <summary>
        /// Identified the Configuracion dependency property
        /// </summary>
        public static readonly DependencyProperty ConfiguracionProperty =
            DependencyProperty.Register("Configuracion", typeof(IConfiguracion),
              typeof(SelectorEmpresa),
              new FrameworkPropertyMetadata(new PropertyChangedCallback(OnConfiguracionChanged)));
        private static void OnConfiguracionChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            SelectorEmpresa selector = (SelectorEmpresa)d;
            selector.cargarDatos();
        }

        /// <summary>
        /// Gets or sets the SELECCIONADA para las llamadas a la API
        /// </summary>
        public string Seleccionada
        {
            get { return (string)GetValue(SeleccionadaProperty); }
            set
            {
                SetValue(SeleccionadaProperty, value);
            }
        }

        /// <summary>
        /// Identified the SELECCIONADA dependency property
        /// </summary>
        public static readonly DependencyProperty SeleccionadaProperty =
            DependencyProperty.Register("Seleccionada", typeof(string),
              typeof(SelectorEmpresa),
              new FrameworkPropertyMetadata(new PropertyChangedCallback(OnSeleccionadaChanged)));

        private static void OnSeleccionadaChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            SelectorEmpresa selector = (SelectorEmpresa)d;
            if (selector.listaEmpresas == null)
            {
                return;
            }
            if (selector.Seleccionada == null)
            {
                selector.empresaSeleccionada = null;
            }
            else
            {
                selector.empresaSeleccionada = selector.listaEmpresas.Where(l => l.empresa == selector.Seleccionada.Trim()).SingleOrDefault();
            }

        }



        public string Etiqueta
        {
            get { return (string)GetValue(EtiquetaProperty); }
            set
            {
                SetValue(EtiquetaProperty, value);
            }
        }

        /// <summary>
        /// Identified the EMPRESA dependency property
        /// </summary>
        public static readonly DependencyProperty EtiquetaProperty =
            DependencyProperty.Register("Etiqueta", typeof(string),
              typeof(SelectorEmpresa),
              new UIPropertyMetadata("Seleccione una empresa:", (d, e) => ((SelectorEmpresa)d).OnPropertyChanged(nameof(visibilidad))));

        /// <summary>
        /// Nesto#669: la lista que ha leído el selector, para quien necesite el nombre de la empresa además de su número. Es solo de salida
        /// (Mode=OneWayToSource).
        /// </summary>
        public IEnumerable<Empresa> Empresas
        {
            get { return (IEnumerable<Empresa>)GetValue(EmpresasProperty); }
            set { SetValue(EmpresasProperty, value); }
        }

        public static readonly DependencyProperty EmpresasProperty =
            DependencyProperty.Register("Empresas", typeof(IEnumerable<Empresa>), typeof(SelectorEmpresa));

        #endregion

        #region "Propiedades"
        private Empresa _empresaSeleccionada;
        public Empresa empresaSeleccionada
        {
            get
            {
                return _empresaSeleccionada;
            }

            set
            {
                _empresaSeleccionada = value;
                OnPropertyChanged("empresaSeleccionada");
                if (empresaSeleccionada != null)
                {
                    Seleccionada = empresaSeleccionada.empresa;
                }
            }
        }
        private ObservableCollection<Empresa> _listaEmpresas;
        public ObservableCollection<Empresa> listaEmpresas
        {
            get
            {
                return _listaEmpresas;
            }
            set
            {
                _listaEmpresas = value;
                OnPropertyChanged("listaEmpresas");
                SetCurrentValue(EmpresasProperty, value);
            }
        }

        public Visibility visibilidad
        {
            get
            {
                return Etiqueta == "" ? Visibility.Collapsed : Visibility.Visible;
            }
        }
        #endregion

        #region "Funciones Auxiliares"
        private async void cargarDatos()
        {
            // Al quitar la vista de la región se anula su DataContext y las dependency properties
            // (Configuracion, Seleccionada) revierten a null disparando este callback async void
            // durante el teardown; sin el guard, el NRE de Configuracion.servidorAPI se reposta al
            // Dispatcher como excepción no controlada y tumba la app al cerrar la ventana.
            if (Configuracion == null)
            {
                return;
            }
            using (HttpClient client = CrearClienteApi())
            {
                HttpResponseMessage response;

                try
                {
                    string urlConsulta = "Empresas";


                    response = await client.GetAsync(urlConsulta);

                    if (response.IsSuccessStatusCode)
                    {
                        string resultado = await response.Content.ReadAsStringAsync();
                        ObservableCollection<Empresa> leidas = JsonConvert.DeserializeObject<ObservableCollection<Empresa>>(resultado);
                        foreach (Empresa empresa in leidas)
                        {
                            empresa.empresa = empresa.empresa.Trim();
                        }
                        listaEmpresas = leidas;
                        if (Seleccionada != null)
                        {
                            empresaSeleccionada = listaEmpresas.Where(l => l.empresa == Seleccionada.Trim()).SingleOrDefault();
                        }
                    }
                }
                catch
                {
                    MessageBox.Show("No se pudieron leer las empresas");
                }
            }
        }

        protected void OnPropertyChanged(string name)
        {
            PropertyChangedEventHandler handler = PropertyChanged;
            if (handler != null)
            {
                handler(this, new PropertyChangedEventArgs(name));
            }
        }
        #endregion

    }
}

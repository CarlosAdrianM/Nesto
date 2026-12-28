using ControlesUsuario.Models;
using ControlesUsuario.Services;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Nesto.Infrastructure.Events;
using Nesto.Models.Nesto.Models;
using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;

namespace ControlesUsuario.ViewModels
{
    public class SelectorClienteViewModel : ObservableObject
    {
        
        private readonly ISelectorClienteService Servicio;
        private readonly IServicioNavegacion _navegacion;
        private readonly IMessenger _messenger;

        public SelectorClienteViewModel(IConfiguracion configuracion, ISelectorClienteService servicio,
            IServicioNavegacion navegacion = null, IMessenger messenger = null)
        {
            Configuracion = configuracion;
            Servicio = servicio;
            _navegacion = navegacion;
            _messenger = messenger;

            listaClientes = new()
            {
                VaciarAlSeleccionar = true
            };
            // Sugerencia 1538: en cuanto hay un cliente elegido, fuera el «no se ha encontrado» y la espera de un alta
            listaClientes.ElementoSeleccionadoChanged += (s, e) =>
            {
                if (e.NewValue != null)
                {
                    QuitarNoEncontrado();
                    DejarDeEsperarAlta();
                    ClienteNuloRechazado = null;
                }
            };
            DarDeAltaClienteCommand = new RelayCommand(DarDeAltaCliente, () => PuedeDarDeAlta);
        }

        #region "Clientes nulos (Carlos 28/12/26)"
        /// <summary>False: no se puede elegir un cliente anulado (estado negativo). True (por defecto): como siempre.</summary>
        public bool PermitirClientesNulos { get; set; } = true;

        private ClienteDTO _clienteNuloRechazado;
        /// <summary>El anulado que se ha buscado y no se ha elegido (null si no lo hay).</summary>
        public ClienteDTO ClienteNuloRechazado
        {
            get => _clienteNuloRechazado;
            private set
            {
                if (SetProperty(ref _clienteNuloRechazado, value))
                {
                    OnPropertyChanged(nameof(HayClienteNuloRechazado));
                    OnPropertyChanged(nameof(TextoClienteNuloRechazado));
                }
            }
        }

        public bool HayClienteNuloRechazado => ClienteNuloRechazado != null;

        public string TextoClienteNuloRechazado
        {
            get
            {
                if (ClienteNuloRechazado is null)
                {
                    return null;
                }
                string nombre = string.IsNullOrWhiteSpace(ClienteNuloRechazado.nombre) ? string.Empty : $" ({ClienteNuloRechazado.nombre.Trim()})";
                return $"El cliente {ClienteNuloRechazado.cliente?.Trim()}, contacto {ClienteNuloRechazado.contacto?.Trim()}{nombre}, está anulado y aquí no se " +
                    "puede elegir. Compruebe el número; si de verdad es esa ficha, hay que recuperarla antes.";
            }
        }

        /// <summary>No se ha dejado elegir un anulado: el control quita el cliente que tuviera puesto la pantalla.</summary>
        public event Action ClienteNuloNoElegido;

        private bool SePuedeElegir(ClienteDTO cliente) => PermitirClientesNulos || cliente.estado >= 0;

        /// <summary>
        /// No se elige, y se quita el que hubiera: si se quedara, el mensaje hablaría de un cliente y la pantalla trabajaría con otro.
        /// </summary>
        private void RechazarClienteNulo(ClienteDTO cliente)
        {
            listaClientes.ElementoSeleccionado = null;
            listaClientes.FiltrosPuestos?.Clear();
            ClienteNuloNoElegido?.Invoke();
            ClienteNuloRechazado = cliente;
        }
        #endregion

        #region "Sugerencia 1538: búsqueda sin resultados y alta"
        public const string TEXTO_DAR_DE_ALTA = "Dar de alta un cliente nuevo";

        // Cada búsqueda lleva su número: el «no se ha encontrado» de una búsqueda vieja no pisa a la nueva
        private int _numeroBusqueda;
        private int _numeroCarga;
        private bool _esperandoAlta;

        private string _textoBuscadoSinResultados;
        /// <summary>Lo buscado que no ha dado ningún cliente (null si la última búsqueda encontró algo o no la hay).</summary>
        public string TextoBuscadoSinResultados
        {
            get => _textoBuscadoSinResultados;
            private set
            {
                if (SetProperty(ref _textoBuscadoSinResultados, value))
                {
                    OnPropertyChanged(nameof(HayNoEncontrado));
                    OnPropertyChanged(nameof(TextoNoEncontrado));
                    OnPropertyChanged(nameof(PuedeDarDeAlta));
                    DarDeAltaClienteCommand?.NotifyCanExecuteChanged();
                }
            }
        }

        public bool HayNoEncontrado => !string.IsNullOrEmpty(TextoBuscadoSinResultados);

        /// <summary>«No se ha encontrado ningún cliente con «631932693».»</summary>
        public string TextoNoEncontrado => HayNoEncontrado ? $"No se ha encontrado ningún cliente con «{TextoBuscadoSinResultados}»." : null;

        private bool _ofrecerAltaCliente;
        /// <summary>La pantalla ofrece el alta (hoy, el selector del pedido nuevo). En el resto, solo el mensaje.</summary>
        public bool OfrecerAltaCliente
        {
            get => _ofrecerAltaCliente;
            set
            {
                if (SetProperty(ref _ofrecerAltaCliente, value))
                {
                    OnPropertyChanged(nameof(PuedeDarDeAlta));
                    DarDeAltaClienteCommand?.NotifyCanExecuteChanged();
                }
            }
        }

        /// <summary>
        /// El menú «Crear Cliente» de la cinta no tiene permiso (lo ve todo el mundo), así que basta con que la pantalla lo ofrezca,
        /// que no haya resultados y que haya navegación.
        /// </summary>
        public bool PuedeDarDeAlta => OfrecerAltaCliente && HayNoEncontrado && _navegacion != null;

        public IRelayCommand DarDeAltaClienteCommand { get; }

        /// <summary>El alta ha creado el cliente que se pidió desde aquí: (empresa, cliente, contacto). El control lo deja elegido.</summary>
        public event Action<string, string, string> ClienteDadoDeAlta;

        /// <summary>
        /// Abre el alta («Crear Cliente», la misma pestaña que la cinta) con lo buscado en su campo y espera a que se cree el cliente
        /// (ClienteCreadoMensaje). Navegar es síncrono: un doble clic solo vuelve a la misma pestaña (y no se registra dos veces).
        /// </summary>
        private void DarDeAltaCliente()
        {
            if (!PuedeDarDeAlta)
            {
                return;
            }
            if (_messenger != null && !_messenger.IsRegistered<ClienteCreadoMensaje>(this))
            {
                _messenger.Register<ClienteCreadoMensaje>(this, (r, m) => ((SelectorClienteViewModel)r).OnClienteCreado(m.Value));
            }
            _esperandoAlta = true;
            _navegacion.RequestNavigate("MainRegion", AltaClienteDesdeBusqueda.VISTA_ALTA, AltaClienteDesdeBusqueda.Parametros(TextoBuscadoSinResultados));
        }

        internal void OnClienteCreado(Clientes creado)
        {
            if (!_esperandoAlta || creado == null || string.IsNullOrWhiteSpace(creado.Nº_Cliente))
            {
                return;
            }
            DejarDeEsperarAlta();
            QuitarNoEncontrado();
            ClienteDadoDeAlta?.Invoke(creado.Empresa?.Trim(), creado.Nº_Cliente.Trim(), creado.Contacto?.Trim());
        }

        /// <summary>Deja de esperar un alta (null-safe, se puede llamar siempre).</summary>
        public void DejarDeEsperarAlta()
        {
            _esperandoAlta = false;
            if (_messenger != null && _messenger.IsRegistered<ClienteCreadoMensaje>(this))
            {
                _messenger.Unregister<ClienteCreadoMensaje>(this);
            }
        }

        internal bool EsperandoAlta => _esperandoAlta;

        private void QuitarNoEncontrado() => TextoBuscadoSinResultados = null;

        /// <summary>
        /// Sin resultados: el mensaje y fuera la «píldora» del texto buscado (la de la barra de filtro), que parecía un cliente elegido.
        /// </summary>
        private void MarcarNoEncontrado(string filtro)
        {
            listaClientes?.FiltrosPuestos?.Clear();
            TextoBuscadoSinResultados = filtro?.Trim();
        }
        #endregion

        private string empresaPorDefecto = "1";
        private string vendedor;
        private string _empresaParametros;
        private bool _preferenciasCargadas;
        
        #region "Propiedades"
        private bool _cargando;
        public bool cargando
        {
            get { return _cargando; }
            set
            {
                if (_cargando != value)
                {
                    _cargando = value;
                    OnPropertyChanged(nameof(cargando));
                    OnPropertyChanged(nameof(visibilidadCargando));
                }
            }
        }
        public IConfiguracion Configuracion { get; set; }

        //private string _contactoSeleccionado;
        //public string contactoSeleccionado
        //{
        //    get
        //    {
        //        return _contactoSeleccionado;
        //    }
        //    set
        //    {
        //        if (SetProperty(ref _contactoSeleccionado, value))
        //        {
        //            if (listaClientes != null && listaClientes.ElementoSeleccionado != null && contactoSeleccionado != null && (listaClientes.ElementoSeleccionado as ClienteDTO).contacto.Trim() != contactoSeleccionado.Trim())
        //            {
        //                // Esto no debería ejecutarlo si estamos cambiando de cliente (o cargando cliente)
        //                (listaClientes.ElementoSeleccionado as ClienteDTO).contacto = contactoSeleccionado;
        //                cargarCliente((listaClientes.ElementoSeleccionado as ClienteDTO).empresa, (listaClientes.ElementoSeleccionado as ClienteDTO).cliente, contactoSeleccionado);
        //            }
        //        }                
        //    }
        //}

        public void ActualizarPropertyChanged()
        {
            OnPropertyChanged(string.Empty);
        }

        private ColeccionFiltrable _listaClientes;
        public ColeccionFiltrable listaClientes
        {
            get
            {
                return _listaClientes;
            }
            set
            {
                _listaClientes = value;
                OnPropertyChanged(nameof(listaClientes));
                OnPropertyChanged(nameof(visibilidadListaClientes));
            }
        }

        public bool visibilidadCargando
        {
            get
            {
                return cargando;
            }
        }
        public bool visibilidadDatosCliente
        {
            get
            {
                return listaClientes?.ElementoSeleccionado != null;
            }
        }
        public bool visibilidadListaClientes
        {
            get
            {
                return !(listaClientes == null || listaClientes.Lista == null || !listaClientes.Lista.Any());
            }
        }

        private bool _visibilidadSelectorEntrega = false;
        public bool visibilidadSelectorEntrega
        {
            get
            {
                return _visibilidadSelectorEntrega;
            }
            set
            {
                _visibilidadSelectorEntrega = value;
                OnPropertyChanged(nameof(visibilidadSelectorEntrega));
                OnPropertyChanged(nameof(MostrarBadgeContactos));
            }
        }

        // Nesto#388: preferencia por usuario (parámetro SelectorClienteContactosExpandidos).
        // true = el panel de contactos se abre solo al seleccionar un cliente.
        private bool _contactosExpandidosPorDefecto;
        public bool ContactosExpandidosPorDefecto
        {
            get => _contactosExpandidosPorDefecto;
            set
            {
                if (SetProperty(ref _contactosExpandidosPorDefecto, value) && _preferenciasCargadas)
                {
                    // Solo persiste cuando lo cambia el usuario (la carga inicial no debe reescribirlo)
                    _ = Configuracion.GuardarParametro(_empresaParametros ?? empresaPorDefecto,
                        Parametros.Claves.SelectorClienteContactosExpandidos, value ? "1" : "0");
                    if (value && listaClientes?.ElementoSeleccionado != null)
                    {
                        visibilidadSelectorEntrega = true;
                    }
                }
            }
        }

        // Carlos 18/11/26: tamaño de letra del nombre y la dirección del cliente (parámetro TamanoLetraSelectorCliente).
        // Es la preferencia de la sesión (la misma para todos los selectores): la lee el arranque de Nesto y aquí, en la
        // ruedita, la cambia el usuario; se aplica al momento en los selectores abiertos y se guarda en su parámetro.
        public TamanoLetraSelectorCliente TamanoNombreYDireccionUsuario
        {
            get => PreferenciaTamanoLetraSelectorCliente.Actual;
            set
            {
                if (value == PreferenciaTamanoLetraSelectorCliente.Actual)
                {
                    return;
                }
                PreferenciaTamanoLetraSelectorCliente.Establecer(value);
                OnPropertyChanged(nameof(TamanoNombreYDireccionUsuario));
                _ = GuardarTamanoNombreYDireccion(value);
            }
        }

        /// <summary>Lo llama el control cuando la preferencia la ha cambiado otro selector (para que la ruedita la refleje).</summary>
        public void AvisarTamanoNombreYDireccionCambiado() => OnPropertyChanged(nameof(TamanoNombreYDireccionUsuario));

        private async Task GuardarTamanoNombreYDireccion(TamanoLetraSelectorCliente tamano)
        {
            try
            {
                await Configuracion.GuardarParametro(Constantes.Empresas.EMPRESA_DEFECTO,
                    Parametros.Claves.TamanoLetraSelectorCliente, ReglaTamanoLetraSelectorCliente.AParametro(tamano));
            }
            catch (Exception ex)
            {
                // En esta sesión ya se ve con el tamaño elegido; si no se ha podido guardar, al reabrir Nesto vuelve el anterior
                System.Diagnostics.Debug.WriteLine($"No se pudo guardar el tamaño de letra del selector de clientes: {ex.Message}");
            }
        }

        // Nesto#388: nº de contactos/direcciones que se verían al desplegar (badge del header).
        private int _numeroContactos;
        public int NumeroContactos
        {
            get => _numeroContactos;
            set
            {
                if (SetProperty(ref _numeroContactos, value))
                {
                    OnPropertyChanged(nameof(MostrarBadgeContactos));
                }
            }
        }

        // Badge discreto solo cuando el panel está colapsado (desplegado ya se ven los contactos).
        public bool MostrarBadgeContactos => NumeroContactos > 0 && !visibilidadSelectorEntrega && visibilidadDatosCliente;

        // Sugerencia 582 (María José): solo en Rapports. Si el usuario es vendedor telefónico, al
        // teclear el cliente sale el contacto en estado 9 y no el principal, y en la lista de la
        // búsqueda ese contacto va el primero de su cliente. Quién es telefónico lo decide la API
        // con el vendedor del usuario; para el resto todo sigue igual.
        public bool PriorizarContactoTelefonico { get; set; }
        #endregion


        #region "Funciones Auxiliares"

        public async Task CargarVendedor(string empresa)
        {
            if (empresa != null)
            {
                vendedor = await Configuracion.leerParametro(empresa, "Vendedor");
            }
            else
            {
                vendedor = await Configuracion.leerParametro(empresaPorDefecto, "Vendedor");
            }
        }

        // Nesto#388: lee la preferencia del usuario ANTES de que se pinte el estado inicial del
        // panel de contactos. Si ya había un cliente seleccionado (carga por binding más rápida
        // que la lectura del parámetro), aplica el estado ahora.
        public async Task CargarPreferencias(string empresa)
        {
            _empresaParametros = empresa ?? empresaPorDefecto;
            string valor = await Configuracion.leerParametro(_empresaParametros,
                Parametros.Claves.SelectorClienteContactosExpandidos);
            _contactosExpandidosPorDefecto = valor?.Trim() == "1";
            OnPropertyChanged(nameof(ContactosExpandidosPorDefecto));
            _preferenciasCargadas = true;
            if (_contactosExpandidosPorDefecto && listaClientes?.ElementoSeleccionado != null)
            {
                visibilidadSelectorEntrega = true;
            }
        }
        private async Task buscarClientes(string empresa, string filtro)
        {
            if (listaClientes == null || empresa == null || Configuracion == null)
            {
                return;
            }

            //listaClientes.ElementoSeleccionado = null;

            if (string.IsNullOrEmpty(filtro))
            {
                return;
            }
            int numero = ++_numeroBusqueda;
            try
            {
                mostrarCargando(true);
                var listaDevuelta = PriorizarContactoTelefonico
                    ? await Servicio.BuscarClientesContactoTelefonicoPrimero(empresa, vendedor, filtro)
                    : await Servicio.BuscarClientes(empresa, vendedor, filtro);
                if (listaDevuelta != null && listaDevuelta.Any(c => !SePuedeElegir(c)))
                {
                    // Hoy la API no trae anulados en esta búsqueda; si los trajera, donde no se permiten no salen
                    ClienteDTO nulo = listaDevuelta.First(c => !SePuedeElegir(c));
                    listaDevuelta = new ObservableCollection<ClienteDTO>(listaDevuelta.Where(SePuedeElegir));
                    if (!listaDevuelta.Any())
                    {
                        if (numero == _numeroBusqueda)
                        {
                            RechazarClienteNulo(nulo);
                        }
                        return;
                    }
                }
                // Sugerencia 1538 (01/12/26, un teléfono de una clienta que aún no existía): sin resultados se decía nada y quedaba la
                // «píldora» con el número, como si hubiera elegido algo. Ahora se dice y se quita la píldora.
                if (numero == _numeroBusqueda && (listaDevuelta == null || !listaDevuelta.Any()))
                {
                    MarcarNoEncontrado(filtro);
                }
                if (listaDevuelta != null)
                {
                    listaClientes.ListaFijada = new ObservableCollection<IFiltrableItem>(listaDevuelta);
                    OnPropertyChanged(nameof(visibilidadListaClientes));
                }
                else
                {
                    if (listaClientes.ListaOriginal == null || !listaClientes.ListaOriginal.Any())
                    {
                        listaClientes.FiltrosPuestos.Clear();
                    }
                }
            }
            catch
            {
                throw new Exception("No se encontró ningún cliente con el texto " + listaClientes.Filtro);
            }
            finally
            {
                mostrarCargando(false);
            }
        }

        public async void cargarCliente(string empresa, string filtro, string contactoSeleccionado)
        {
            if (filtro == null || empresa == null || Configuracion == null)
            {
                return;
            }
            visibilidadSelectorEntrega = false;
            string cliente = listaClientes.ElementoSeleccionado != null && listaClientes.Lista.Any() ? (listaClientes.ElementoSeleccionado as ClienteDTO).cliente : filtro;
            listaClientes.Lista = new();
            // Sugerencia 1538: lo de la búsqueda anterior fuera; y el indicador desde la primera llamada (antes solo en la segunda)
            QuitarNoEncontrado();
            ClienteNuloRechazado = null;
            int numeroCarga = ++_numeroCarga;
            mostrarCargando(true);

            try
            {
                //if (listaClientes.ElementoSeleccionado != null && (listaClientes.ElementoSeleccionado as ClienteDTO).cliente.Trim() != cliente.Trim())
                //{
                //    contactoSeleccionado = null;
                //}

                ClienteDTO clienteLeido = PriorizarContactoTelefonico && string.IsNullOrWhiteSpace(contactoSeleccionado)
                    ? await Servicio.CargarClienteContactoTelefonico(empresa, cliente, vendedor)
                    : await Servicio.CargarCliente(empresa, cliente, contactoSeleccionado);

                if (clienteLeido != null && !SePuedeElegir(clienteLeido))
                {
                    if (numeroCarga == _numeroCarga) // si ya se ha buscado otro, este no lo quita
                    {
                        RechazarClienteNulo(clienteLeido);
                    }
                    return;
                }
                if (clienteLeido != null)
                {
                    if ((listaClientes.ElementoSeleccionado as ClienteDTO)?.cliente == clienteLeido.cliente &&
                    (listaClientes.ElementoSeleccionado as ClienteDTO)?.contacto == clienteLeido.contacto)
                    {
                        AbrirContactosSiProcede();
                        return;
                    }
                    listaClientes.ElementoSeleccionado = clienteLeido;
                    //(listaClientes.ElementoSeleccionado as ClienteDTO).contacto = contactoSeleccionado;
                    //this.contactoSeleccionado = clienteLeido.contacto;
                    AbrirContactosSiProcede();
                }
                else
                {
                    //ClienteDTO clienteLeidoSinContacto = await Servicio.CargarCliente(empresa, cliente, null);

                    //if (clienteLeidoSinContacto != null)
                    //{
                    //    if ((listaClientes.ElementoSeleccionado as ClienteDTO)?.cliente == clienteLeidoSinContacto.cliente &&
                    //    (listaClientes.ElementoSeleccionado as ClienteDTO)?.contacto == clienteLeidoSinContacto.contacto)
                    //    {
                    //        return;
                    //    }
                    //    listaClientes.ElementoSeleccionado = clienteLeidoSinContacto;
                    //    //(listaClientes.ElementoSeleccionado as ClienteDTO).contacto = contactoSeleccionado;
                    //    //this.contactoSeleccionado = clienteLeido.contacto;
                    //}
                    //else
                    //{
                    if (filtro == (listaClientes.ElementoSeleccionado as ClienteDTO)?.cliente)
                    {
                        return; // se ha buscado un cliente que no existe
                    }
                    await buscarClientes(empresa, filtro);
                    //}                    
                }
            }
            catch (Exception)
            {
                await buscarClientes(empresa, filtro);
            }
            finally
            {
                mostrarCargando(false);
            }
        }

        // Nesto#388: con la preferencia "desplegado por defecto", el panel de contactos se abre
        // solo al quedar un cliente seleccionado (cargarCliente lo cierra al empezar a cambiar).
        private void AbrirContactosSiProcede()
        {
            if (ContactosExpandidosPorDefecto)
            {
                visibilidadSelectorEntrega = true;
            }
        }

        // Si creamos la propiedad Cargando, entonces se podría usar este método para mostrar/ocultar el cargando
        private void mostrarCargando(bool estado)
        {
            cargando = estado;
            OnPropertyChanged(nameof(cargando));
        }




        #endregion


    }
}

using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.VisualBasic;
using Nesto.Models.Nesto.Models;
using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using Xceed.Wpf.Toolkit;
using CommunityToolkit.Mvvm.ComponentModel;
using Nesto.Infrastructure.Events;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Modulos.Cliente.Models;
using System.Collections.Generic;

namespace Nesto.Modulos.Cliente
{
    public class CrearClienteViewModel: ObservableObject, IReceptorNavegacion
    {
        private const string DATOS_FISCALES = "DatosFiscales";
        public const string DATOS_GENERALES = "DatosGenerales";
        public const string DATOS_COMISIONES = "DatosComisiones";
        private const string DATOS_PAGO = "DatosPago";
        private const string DATOS_CONTACTO = "DatosContacto";
        private IServicioNavegacion Navegacion { get; }
        public IConfiguracion Configuracion { get; set; }
        private IClienteService Servicio { get; }

        private IMessenger Messenger { get; }
        private IServicioDialogos DialogService { get; }

        public CrearClienteViewModel(IServicioNavegacion navegacion, IConfiguracion configuracion, IClienteService servicio, IMessenger messenger, IServicioDialogos dialogService,
            IOrigenesClienteService servicioOrigenes = null, IServicioCambioFiscal servicioCambioFiscal = null,
            IServicioClubOroPlatino servicioClub = null)
        {
            ServicioClub = servicioClub; // sugerencia 1765
            Navegacion = navegacion;
            ServicioOrigenes = servicioOrigenes; // Nesto#523
            ServicioCambioFiscal = servicioCambioFiscal; // NestoAPI#876 (corte nuevo)
            BloquesCopiarDelAnterior = new ObservableCollection<FilaBloqueCambioFiscal>(BloquesCambioFiscal.TODOS.Select(b => new FilaBloqueCambioFiscal(b)));
            Configuracion = configuracion;
            Servicio = servicio;
            Messenger = messenger;
            DialogService = dialogService;

            // 19/11/26: las dos direcciones del alta, con el mismo núcleo.
            DireccionFiscal = new BloqueDireccionAlta(servicio, () => !EsUnaModificacion);
            DireccionFiscal.PropertyChanged += AlCambiarDireccionFiscal;
            DireccionFiscal.FocoEnDireccionSolicitado += (s, e) => FocoEnDireccionSolicitado?.Invoke(this, e);
            DireccionEntrega = new BloqueDireccionAlta(servicio, () => true, direccionObligatoria: true, prefijoMotivo: PREFIJO_ENTREGA)
            {
                MostrarComentarios = true
            };
            DireccionEntrega.PropertyChanged += AlCambiarDireccionEntrega;

            AbrirModuloCommand = new RelayCommand(OnAbrirModulo);
            AbrirModelo347Command = new RelayCommand(OnAbrirModelo347);
            AbrirExtractoClienteCommand = new RelayCommand(OnAbrirExtractoCliente);
            AbrirNifIncorrectosCommand = new RelayCommand(OnAbrirNifIncorrectos);
            AbrirCodigosPostalesCommand = new RelayCommand(OnAbrirCodigosPostales, CanAbrirCodigosPostales);
            AbrirImportarLeadsMetaCommand = new RelayCommand(() => Navegacion.RequestNavigate("MainRegion", "ImportarLeadsMetaView"), () => PuedeImportarLeadsMeta); // NestoAPI#623 corte 4
            AbrirHorariosPorRevisarCommand = new RelayCommand(() => Navegacion.RequestNavigate("MainRegion", "HorariosPorRevisarView"), CanAbrirHorariosPorRevisar); // Nesto#584
            AbrirEventosCommand = new RelayCommand(OnAbrirEventos, () => PuedeVerEventos); // NestoAPI#591; Nesto#619: para todos
            AbrirSenalesEventosCommand = new RelayCommand(OnAbrirSenalesEventos, () => PuedeVerSenalesEventos); // NestoAPI#591
            // NestoAPI#918 corte 3: quién ve qué y quién aprueba lo decide la API. Sugerencia 1765: y a quién se le enseña en el menú
            AbrirClubOroPlatinoCommand = new RelayCommand(() => Navegacion.RequestNavigate("MainRegion", NotificacionBuzon.VISTA_CLUB_ORO_PLATINO), () => PuedeVerClub);
            AnnadirPersonaContactoCommand = new RelayCommand(OnAnnadirPersonaContacto);
            BorrarPersonaContactoCommand = new RelayCommand<PersonaContactoDTO>(OnBorrarPersonaContacto);
            MarcarFacturacionElectronicaCommand = new RelayCommand<PersonaContactoDTO>(OnMarcarFacturacionElectronica); // sugerencia 1687
            CrearClienteCommand = new RelayCommand(OnCrearCliente);
            LimpiarDireccionCommand = DireccionFiscal.LimpiarDireccionCommand;
            LimpiarDireccionCalleNumeroCommand = DireccionFiscal.LimpiarDireccionCalleNumeroCommand; // Nesto#480

            Titulo = "Crear Cliente";
            PersonasContacto = new ObservableCollection<PersonaContactoDTO>()
            {
                new PersonaContactoDTO()
            };

            // Nesto#523: el catálogo de orígenes se pide al abrir, sin bloquear la pantalla.
            CargaOrigenesEnCurso = CargarOrigenesAsync();
        }

        #region "Origen del cliente (Nesto#523, NestoAPI#623)"
        private IOrigenesClienteService ServicioOrigenes { get; }

        /// <summary>«(ninguno)» y los orígenes activos de la API. Vacío (solo «(ninguno)») con la API vieja.</summary>
        public ObservableCollection<OrigenClienteModel> Origenes { get; } = new ObservableCollection<OrigenClienteModel> { new OrigenClienteModel() };

        /// <summary>La carga del catálogo lanzada en el constructor (para esperarla en las pruebas).</summary>
        internal Task CargaOrigenesEnCurso { get; }

        /// <summary>Hay catálogo: sin él (API sin el endpoint) el desplegable no se ve.</summary>
        public bool HayOrigenes => Origenes.Count > 1;

        /// <summary>Al modificar se entra directamente en «Datos generales»: allí se ve también el origen.</summary>
        public bool MostrarOrigenEnDatosGenerales => HayOrigenes && EsUnaModificacion;

        private string clienteOrigen;
        /// <summary>Código del origen que se manda en el POST/PUT (null = sin origen).</summary>
        public string ClienteOrigen
        {
            get => clienteOrigen;
            set
            {
                string nuevo = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
                if (SetProperty(ref clienteOrigen, nuevo))
                {
                    AsegurarOrigenEnLista(nuevo, null);
                    OnPropertyChanged(nameof(OrigenSeleccionado));
                    OnPropertyChanged(nameof(PideClienteAnterior)); // NestoAPI#876
                    OnPropertyChanged(nameof(MostrarBloquesCopiarDelAnterior));
                    OnPropertyChanged(nameof(SePuedeAvanzarADatosGenerales));
                    NotificarSePuedeCrearCliente();
                }
            }
        }

        /// <summary>NestoAPI#876: origen de un cliente que ya lo era y factura con otra razón social o NIF (número nuevo).</summary>
        public const string ORIGEN_CAMBIO_FISCAL = "CAMBIO-FISCAL";

        /// <summary>NestoAPI#876: en un alta con origen «Cambio de forma fiscal» hay que indicar el número de cliente que tenía antes.</summary>
        public bool PideClienteAnterior => !EsUnaModificacion && EsCambioFiscal(ClienteOrigen);

        internal static bool EsCambioFiscal(string origen)
            => string.Equals(origen?.Trim(), ORIGEN_CAMBIO_FISCAL, StringComparison.OrdinalIgnoreCase);

        private string clienteAnterior;
        /// <summary>NestoAPI#876: el número de cliente anterior (solo viaja en el alta con origen CAMBIO-FISCAL). La API comprueba que existe.</summary>
        public string ClienteAnterior
        {
            get => clienteAnterior;
            set
            {
                if (SetProperty(ref clienteAnterior, string.IsNullOrWhiteSpace(value) ? null : value.Trim()))
                {
                    OnPropertyChanged(nameof(MostrarBloquesCopiarDelAnterior)); // NestoAPI#876 (corte nuevo)
                    OnPropertyChanged(nameof(SePuedeAvanzarADatosGenerales));
                    NotificarSePuedeCrearCliente();
                }
            }
        }

        /// <summary>NestoAPI#876: lo que se manda en el POST (null si el origen no es «Cambio de forma fiscal» o es una modificación).</summary>
        internal string ClienteAnteriorParaAlta => PideClienteAnterior ? ClienteAnterior : null;

        /// <summary>NestoAPI#876 (corte nuevo): copiar las condiciones del anterior y pasar sus pedidos (sin él, solo el número, como antes).</summary>
        private IServicioCambioFiscal ServicioCambioFiscal { get; }

        /// <summary>
        /// NestoAPI#876 (corte nuevo): con el cliente anterior, una casilla por bloque (todas marcadas) de lo que se copia tras el alta.
        /// Caso del 26/11/26: al dar de alta el cliente nuevo de un distribuidor no se copió nada y hubo que arreglarlo con scripts.
        /// </summary>
        public ObservableCollection<FilaBloqueCambioFiscal> BloquesCopiarDelAnterior { get; }

        /// <summary>Las casillas se ven con el número de cliente anterior puesto.</summary>
        public bool MostrarBloquesCopiarDelAnterior => PideClienteAnterior && ClienteAnterior != null;

        /// <summary>Lo que viaja en el POST: los bloques marcados; sin cliente anterior o sin ninguno marcado, null (no se copia nada).</summary>
        internal List<string> CopiarDelAnteriorParaAlta => ClienteAnteriorParaAlta == null ? null : ReglasPantallaCambioFiscal.CopiarDelAnterior(BloquesCopiarDelAnterior);

        internal const string MOTIVO_FALTA_CLIENTE_ANTERIOR =
            "Con el origen «Cambio de forma fiscal» indique el número de cliente que tenía antes (en «Datos fiscales», debajo del origen).";

        public OrigenClienteModel OrigenSeleccionado
        {
            get => Origenes.FirstOrDefault(o => string.Equals(o.Codigo?.Trim(), ClienteOrigen, StringComparison.OrdinalIgnoreCase)) ?? Origenes[0];
            set
            {
                // null llega de la vista cuando se cambia el elemento elegido de la lista (al llegar el catálogo): no es «quitarlo».
                // «(ninguno)» es un elemento con Codigo null.
                if (value != null)
                {
                    ClienteOrigen = value.Codigo;
                }
            }
        }

        private async Task CargarOrigenesAsync()
        {
            if (ServicioOrigenes == null)
            {
                return;
            }
            try
            {
                List<OrigenClienteModel> leidos = await ServicioOrigenes.LeerOrigenes();
                if (leidos == null)
                {
                    return;
                }
                foreach (OrigenClienteModel origen in leidos.Where(o => o != null && !string.IsNullOrWhiteSpace(o.Codigo)))
                {
                    // Si ya estaba (el del cliente, puesto al precargar antes de llegar el catálogo), se cambia por el del catálogo.
                    OrigenClienteModel yaEstaba = Origenes.FirstOrDefault(o => string.Equals(o.Codigo?.Trim(), origen.Codigo.Trim(), StringComparison.OrdinalIgnoreCase));
                    if (yaEstaba == null)
                    {
                        Origenes.Add(origen);
                    }
                    else
                    {
                        Origenes[Origenes.IndexOf(yaEstaba)] = origen;
                    }
                }
            }
            catch (Exception)
            {
                // Con la API vieja o caída el alta sigue igual, sin origen y sin error.
            }
            ProponerOrigen();
            NotificarOrigenes();
        }

        /// <summary>
        /// NestoAPI#848: en un alta, el origen que la API propone para este usuario (Paloma → Tienda de Alcobendas…) sale ya elegido.
        /// Se puede cambiar o dejar en «(ninguno)». Nunca al modificar ni si ya hay uno elegido. Se propone una sola vez, al llegar el
        /// catálogo (hasta entonces el desplegable no se ve, así que el usuario no ha podido elegir antes).
        /// </summary>
        private void ProponerOrigen()
        {
            if (EsUnaModificacion || ClienteOrigen != null)
            {
                return;
            }
            OrigenClienteModel propuesto = Origenes.FirstOrDefault(o => o.PropuestoParaElUsuario && !string.IsNullOrWhiteSpace(o.Codigo));
            if (propuesto != null)
            {
                ClienteOrigen = propuesto.Codigo;
            }
        }

        /// <summary>Un origen que ya tiene el cliente y no está en el catálogo (inactivo) se añade para no perderlo al guardar.</summary>
        private void AsegurarOrigenEnLista(string codigo, string descripcion)
        {
            if (string.IsNullOrWhiteSpace(codigo) || Origenes.Any(o => string.Equals(o.Codigo?.Trim(), codigo, StringComparison.OrdinalIgnoreCase)))
            {
                return;
            }
            Origenes.Add(new OrigenClienteModel { Codigo = codigo, Descripcion = string.IsNullOrWhiteSpace(descripcion) ? codigo : descripcion });
            NotificarOrigenes();
        }

        private void NotificarOrigenes()
        {
            OnPropertyChanged(nameof(HayOrigenes));
            OnPropertyChanged(nameof(MostrarOrigenEnDatosGenerales));
            OnPropertyChanged(nameof(OrigenSeleccionado));
        }

        /// <summary>Al modificar: el origen que trae la API en el DTO o, si no viene, el de <c>GET Clientes/{empresa}/{cliente}/Origen</c>.</summary>
        private async Task PrecargarOrigenAsync(string empresa, string cliente, string origenDelDto)
        {
            if (!string.IsNullOrWhiteSpace(origenDelDto) || ServicioOrigenes == null)
            {
                ClienteOrigen = origenDelDto;
                return;
            }
            // NestoAPI#848: si el catálogo llegó antes con un origen propuesto, al modificar no vale: manda el del cliente.
            ClienteOrigen = null;
            try
            {
                OrigenDeClienteModel origen = await ServicioOrigenes.LeerOrigen(empresa, cliente);
                if (!string.IsNullOrWhiteSpace(origen?.Origen))
                {
                    AsegurarOrigenEnLista(origen.Origen.Trim(), origen.Descripcion);
                    ClienteOrigen = origen.Origen;
                }
            }
            catch (Exception)
            {
                // Sin origen: no impide modificar el cliente.
            }
        }
        #endregion

        #region "Propiedades"
        #region La dirección fiscal y la de entrega (núcleo común: BloqueDireccionAlta, 19/11/26)
        /// <summary>
        /// La dirección fiscal (la de siempre). Las propiedades «Cliente…» de la dirección de este ViewModel son la misma cosa con su
        /// nombre de antes (las usan la vista y las pruebas): leen y escriben en este bloque, que avisa de sus cambios con ese nombre.
        /// </summary>
        public BloqueDireccionAlta DireccionFiscal { get; }

        /// <summary>
        /// Alta con dirección de entrega distinta (19/11/26, Carlos): la segunda dirección, el mismo bloque que la fiscal («pedimos todo» en
        /// las dos). Solo cuenta si <see cref="EntregaEnOtraDireccion"/>; la API crea con ella un contacto al que apunta la entrega por defecto.
        /// </summary>
        public BloqueDireccionAlta DireccionEntrega { get; }

        public const string PREFIJO_ENTREGA = "Dirección de entrega: ";

        /// <summary>Solo al crear un cliente nuevo (ni al crear un contacto de uno que ya existe ni al modificar).</summary>
        public bool PuedeIndicarEntregaEnOtraDireccion => !EsUnaModificacion && !ClienteEsContacto;

        private bool entregaEnOtraDireccion;
        /// <summary>«La entrega es en otra dirección»: abre el segundo bloque de dirección.</summary>
        public bool EntregaEnOtraDireccion
        {
            get => entregaEnOtraDireccion;
            set
            {
                if (SetProperty(ref entregaEnOtraDireccion, value))
                {
                    if (value && string.IsNullOrWhiteSpace(DireccionEntrega.Telefono))
                    {
                        DireccionEntrega.Telefono = ClienteTelefono; // se propone el de la fiscal; se puede cambiar
                    }
                    OnPropertyChanged(nameof(HayDireccionEntrega));
                    NotificarSePuedeCrearCliente();
                }
            }
        }

        /// <summary>La dirección de entrega cuenta (marcada y en un alta de cliente nuevo).</summary>
        public bool HayDireccionEntrega => EntregaEnOtraDireccion && PuedeIndicarEntregaEnOtraDireccion;

        // Nombre en el bloque → nombre de siempre en este ViewModel (los que no están, se llaman igual).
        private static readonly Dictionary<string, string> NOMBRES_FISCAL = new Dictionary<string, string>
        {
            { nameof(BloqueDireccionAlta.CodigoPostal), nameof(ClienteCodigoPostal) },
            { nameof(BloqueDireccionAlta.Direccion), nameof(ClienteDireccion) },
            { nameof(BloqueDireccionAlta.CalleNumero), nameof(ClienteDireccionCalleNumero) },
            { nameof(BloqueDireccionAlta.NumeroCalle), nameof(ClienteNumeroCalle) },
            { nameof(BloqueDireccionAlta.TipoLugar), nameof(ClienteTipoLugar) },
            { nameof(BloqueDireccionAlta.Portal), nameof(ClientePortal) },
            { nameof(BloqueDireccionAlta.Piso), nameof(ClientePiso) },
            { nameof(BloqueDireccionAlta.Puerta), nameof(ClientePuerta) },
            { nameof(BloqueDireccionAlta.NumeroLocal), nameof(ClienteNumeroLocal) },
            { nameof(BloqueDireccionAlta.Rotulo), nameof(ClienteRotulo) },
            { nameof(BloqueDireccionAlta.NumeroNave), nameof(ClienteNumeroNave) },
            { nameof(BloqueDireccionAlta.OtroTexto), nameof(ClienteOtroTexto) },
            { nameof(BloqueDireccionAlta.PaisDireccion), nameof(ClientePaisDireccion) },
            { nameof(BloqueDireccionAlta.Poblacion), nameof(ClientePoblacion) },
            { nameof(BloqueDireccionAlta.Provincia), nameof(ClienteProvincia) },
            { nameof(BloqueDireccionAlta.Ruta), nameof(ClienteRuta) },
            { nameof(BloqueDireccionAlta.Telefono), nameof(ClienteTelefono) },
            { nameof(BloqueDireccionAlta.ComentariosRuta), nameof(ClienteComentariosRuta) },
            { nameof(BloqueDireccionAlta.ComentariosPicking), nameof(ClienteComentariosPicking) },
            { nameof(BloqueDireccionAlta.DireccionValidada), nameof(ClienteDireccionValidada) },
        };

        private void AlCambiarDireccionFiscal(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            OnPropertyChanged(NOMBRES_FISCAL.TryGetValue(e.PropertyName ?? string.Empty, out string nombre) ? nombre : e.PropertyName);
            if (e.PropertyName == nameof(BloqueDireccionAlta.MotivoNoSePuedeCrear))
            {
                NotificarSePuedeCrearCliente();
            }
        }

        private void AlCambiarDireccionEntrega(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(BloqueDireccionAlta.MotivoNoSePuedeCrear))
            {
                NotificarSePuedeCrearCliente();
            }
        }

        public string ClienteCodigoPostal { get => DireccionFiscal.CodigoPostal; set => DireccionFiscal.CodigoPostal = value; }

        /// <summary>NestoAPI#596: el CP en el formato canónico (se llama al salir del cuadro y antes de validar).</summary>
        public void NormalizarCodigoPostal() => DireccionFiscal.NormalizarCodigoPostal();
        public string ClienteContacto { get; set; }
        public bool ClienteDatosPagoValidados { get; set; }
        public string ClienteDireccion { get => DireccionFiscal.Direccion; set => DireccionFiscal.Direccion = value; }
        public bool NumeroSinDarPorGoogle => DireccionFiscal.NumeroSinDarPorGoogle;
        public string ClienteNumeroCalle { get => DireccionFiscal.NumeroCalle; set => DireccionFiscal.NumeroCalle = value; }
        public bool NumeroConfirmadoSinGoogle => DireccionFiscal.NumeroConfirmadoSinGoogle;
        public const string TITULO_NUMERO_SIN_GOOGLE = BloqueDireccionAlta.TITULO_NUMERO_SIN_GOOGLE;
        public IReadOnlyList<TipoLugarModel> TiposLugar => Direccion2Cliente.TIPOS;
        public string ClienteTipoLugar { get => DireccionFiscal.TipoLugar; set => DireccionFiscal.TipoLugar = value; }
        /// <summary>«¿Qué es?» solo en las altas (la ficha del cliente lo tendrá en el corte 2 de NestoAPI#874).</summary>
        public bool EsAlta => !EsUnaModificacion;
        public bool EsPiso => DireccionFiscal.EsPiso;
        public bool EsLocal => DireccionFiscal.EsLocal;
        public bool EsNave => DireccionFiscal.EsNave;
        public bool EsOtro => DireccionFiscal.EsOtro;
        public string ClientePortal { get => DireccionFiscal.Portal; set => DireccionFiscal.Portal = value; }
        public string ClientePiso { get => DireccionFiscal.Piso; set => DireccionFiscal.Piso = value; }
        public string ClientePuerta { get => DireccionFiscal.Puerta; set => DireccionFiscal.Puerta = value; }
        public string ClienteNumeroLocal { get => DireccionFiscal.NumeroLocal; set => DireccionFiscal.NumeroLocal = value; }
        public string ClienteRotulo { get => DireccionFiscal.Rotulo; set => DireccionFiscal.Rotulo = value; }
        public string ClienteNumeroNave { get => DireccionFiscal.NumeroNave; set => DireccionFiscal.NumeroNave = value; }
        public string ClienteOtroTexto { get => DireccionFiscal.OtroTexto; set => DireccionFiscal.OtroTexto = value; }
        public string Direccion2Compuesta => DireccionFiscal.Direccion2Compuesta;
        public string MotivoDireccion2 => DireccionFiscal.MotivoDireccion2;
        public const string MOTIVO_SIN_NUMERO = BloqueDireccionAlta.MOTIVO_SIN_NUMERO;
        public string ClienteDireccionCalleNumero { get => DireccionFiscal.CalleNumero; set => DireccionFiscal.CalleNumero = value; }
        public bool DireccionVerificadaPorGoogle { get => DireccionFiscal.DireccionVerificadaPorGoogle; set => DireccionFiscal.DireccionVerificadaPorGoogle = value; }
        public bool CodigoPostalSinDarPorGoogle => DireccionFiscal.CodigoPostalSinDarPorGoogle;
        public bool CodigoPostalIsEnabled => DireccionFiscal.CodigoPostalIsEnabled;
        public string AyudaCodigoPostal => DireccionFiscal.AyudaCodigoPostal;
        public bool DireccionEsSoloLectura => DireccionFiscal.DireccionEsSoloLectura;
        public string PoblacionGoogle => DireccionFiscal.PoblacionGoogle;
        public string ProvinciaGoogle => DireccionFiscal.ProvinciaGoogle;
        public ObservableCollection<SugerenciaDireccionModel> SugerenciasDireccion => DireccionFiscal.SugerenciasDireccion;
        public bool HaySugerenciasDireccion { get => DireccionFiscal.HaySugerenciasDireccion; set => DireccionFiscal.HaySugerenciasDireccion = value; }
        public SugerenciaDireccionModel SugerenciaDireccionSeleccionada { get => DireccionFiscal.SugerenciaDireccionSeleccionada; set => DireccionFiscal.SugerenciaDireccionSeleccionada = value; }
        public void MoverSeleccionSugerencias(int delta) => DireccionFiscal.MoverSeleccionSugerencias(delta);
        public Task<bool> AplicarSugerenciaSeleccionadaAsync() => DireccionFiscal.AplicarSugerenciaSeleccionadaAsync();
        public void CerrarSugerenciasDireccion() => DireccionFiscal.CerrarSugerenciasDireccion();
        public Task AplicarSugerenciaDireccionAsync(SugerenciaDireccionModel sugerencia) => DireccionFiscal.AplicarSugerenciaDireccionAsync(sugerencia);
        public string ClientePaisDireccion { get => DireccionFiscal.PaisDireccion; set => DireccionFiscal.PaisDireccion = value; }
        public string ClientePoblacion { get => DireccionFiscal.Poblacion; set => DireccionFiscal.Poblacion = value; }
        public string ClienteProvincia { get => DireccionFiscal.Provincia; set => DireccionFiscal.Provincia = value; }
        public string ClienteRuta { get => DireccionFiscal.Ruta; set => DireccionFiscal.Ruta = value; }
        public string ClienteTelefono { get => DireccionFiscal.Telefono; set => DireccionFiscal.Telefono = value; }
        public string ClienteComentariosRuta { get => DireccionFiscal.ComentariosRuta; set => DireccionFiscal.ComentariosRuta = value; }
        public string ClienteComentariosPicking { get => DireccionFiscal.ComentariosPicking; set => DireccionFiscal.ComentariosPicking = value; }
        public bool ClienteDireccionValidada { get => DireccionFiscal.DireccionValidada; set => DireccionFiscal.DireccionValidada = value; }
        public bool TieneDireccion => DireccionFiscal.TieneDireccion;
        public bool NoTieneDireccion => DireccionFiscal.NoTieneDireccion;

        /// <summary>
        /// Nesto#480: sin una dirección elegida de Google no se crea el cliente. Espejo de lo que hace el servidor (NestoAPI#499 y #874):
        /// solo en las altas, y solo si hay dirección. Con «La entrega es en otra dirección», también la de entrega (que entonces es obligatoria).
        /// </summary>
        public bool SePuedeCrearCliente => MotivoNoSePuedeCrearCliente == null;

        public bool NoSePuedeCrearCliente => !SePuedeCrearCliente;

        public string MotivoNoSePuedeCrearCliente
        {
            get
            {
                if (EsUnaModificacion)
                {
                    // Carlos 20/11/26: con la calle cambiada, revisar antes «¿Qué es?» (confirmar, cambiar o quitar)
                    return DireccionFiscal.MotivoNoSePuedeCrear;
                }
                return DireccionFiscal.MotivoNoSePuedeCrear ?? (HayDireccionEntrega ? DireccionEntrega.MotivoNoSePuedeCrear : null)
                    ?? (PideClienteAnterior && ClienteAnterior == null ? MOTIVO_FALTA_CLIENTE_ANTERIOR : null); // NestoAPI#876
            }
        }

        private void NotificarSePuedeCrearCliente()
        {
            OnPropertyChanged(nameof(SePuedeCrearCliente));
            OnPropertyChanged(nameof(NoSePuedeCrearCliente));
            OnPropertyChanged(nameof(MotivoNoSePuedeCrearCliente));
        }
        #endregion

        private string clienteComentarios;
        public string ClienteComentarios
        {
            get { return clienteComentarios; }
            set { SetProperty(ref clienteComentarios, value); }
        }
        // Nesto#432: días que el cliente cierra (NestoAPI#362/#471). Un checkbox por día laborable;
        // la API recibe la cadena de 5 posiciones. Por defecto abre todos los días (11111).
        private readonly bool[] sirveDia = { true, true, true, true, true };
        public bool SirveLunes { get => sirveDia[0]; set => CambiarDia(0, value); }
        public bool SirveMartes { get => sirveDia[1]; set => CambiarDia(1, value); }
        public bool SirveMiercoles { get => sirveDia[2]; set => CambiarDia(2, value); }
        public bool SirveJueves { get => sirveDia[3]; set => CambiarDia(3, value); }
        public bool SirveViernes { get => sirveDia[4]; set => CambiarDia(4, value); }
        private static readonly string[] nombresSirveDia = { nameof(SirveLunes), nameof(SirveMartes), nameof(SirveMiercoles), nameof(SirveJueves), nameof(SirveViernes) };
        private void CambiarDia(int indice, bool valor)
        {
            if (sirveDia[indice] == valor)
            {
                return;
            }
            sirveDia[indice] = valor;
            OnPropertyChanged(nombresSirveDia[indice]);
            OnPropertyChanged(nameof(DiasEnServir));
        }
        /// <summary>La cadena tal como viaja a la API: "01111" = cierra los lunes.</summary>
        public string DiasEnServir
        {
            get => string.Concat(sirveDia.Select(d => d ? '1' : '0'));
            set
            {
                // Un dato ausente o roto (longitud distinta de 5, caracteres raros) se muestra como
                // "abre todos los días", igual que lo interpreta el picking (NestoAPI#362).
                string dias = value?.Trim();
                bool valido = dias != null && dias.Length == 5 && dias.All(c => c == '0' || c == '1') && dias.Contains('1');
                for (int i = 0; i < 5; i++)
                {
                    CambiarDia(i, !valido || dias[i] == '1');
                }
            }
        }
        public string ClienteEmpresa { get; set; }
        private bool clienteEsContacto;
        public bool ClienteEsContacto {
            get => clienteEsContacto;
            set { 
                SetProperty(ref clienteEsContacto, value);
                OnPropertyChanged(nameof(EsCreandoContacto));
                NotificarEntregaEnOtraDireccion(); // 19/11/26: un contacto no lleva dirección de entrega aparte
            }
        }
        public short? ClienteEstado { get; set; }
        private string clienteFormaPago;
        public string ClienteFormaPago
        {
            get { return clienteFormaPago; }
            set { SetProperty(ref clienteFormaPago, value); }
        }
        private string clienteIban;
        public string ClienteIban
        {
            get { return clienteIban; }
            set { SetProperty(ref clienteIban, value); }
        }
        private string clienteNif;
        public string ClienteNif {
            get {
                return clienteNif;
            }
            set {
                SetProperty(ref clienteNif, value);
                NifValidado = false;
                // NestoAPI#388: NIF nuevo, censo por preguntar. Si no se reseteara, una vez caído
                // en modo degradado el campo del nombre seguiría abierto el resto de la sesión
                // aunque ya se hubiera importado el certificado renovado.
                NombreLoDebeEscribirElUsuario = false;
                //OnPropertyChanged(nameof(NombreIsEnabled));
                OnPropertyChanged(nameof(SePuedeAvanzarADatosGenerales));
            }
        }
        // NestoAPI#355: país ISO-2 del cliente. Default España; si es extranjero, el NIF puede
        // ser un NIF-IVA intracomunitario y NO se valida contra el censo de la AEAT (que solo
        // conoce NIF españoles). El SelectorPais guarda aquí el código.
        private string clientePais = "ES";
        public string ClientePais {
            get { return clientePais; }
            set {
                SetProperty(ref clientePais, value);
                NifValidado = false;
                // Nesto#436: por defecto la dirección está en el país fiscal; si difieren (fiscal
                // Alemania, vive en Francia) el usuario cambia el selector de país de la dirección.
                ClientePaisDireccion = value;
                OnPropertyChanged(nameof(EsPaisExtranjero));
                OnPropertyChanged(nameof(NombreIsEnabled));
                OnPropertyChanged(nameof(SePuedeAvanzarADatosGenerales));
            }
        }

        public bool EsPaisExtranjero => !string.IsNullOrWhiteSpace(ClientePais)
            && !string.Equals(ClientePais.Trim(), "ES", StringComparison.OrdinalIgnoreCase);
        private string clienteNombre;
        public string ClienteNombre {
            get {
                return clienteNombre;
            }
            set
            {
                SetProperty(ref clienteNombre, value);
                OnPropertyChanged(nameof(SePuedeAvanzarADatosGenerales));
            }
        }
        private string clienteNumero;
        public string ClienteNumero {
            get { return clienteNumero; }
            set { SetProperty(ref clienteNumero, value); }
        }
        private string clientePlazosPago;
        public string ClientePlazosPago
        {
            get { return clientePlazosPago; }
            set { SetProperty(ref clientePlazosPago, value); }
        }
        private bool clienteTieneEstetica;
        public bool ClienteTieneEstetica {
            get { return clienteTieneEstetica; }
            set {
                if (SetProperty(ref clienteTieneEstetica, value) && value)
                {
                    ClienteEsAlumna = false; // Nesto#555: un centro con estética no es alumna ni público
                    ClienteEsPublico = false;
                }
                OnPropertyChanged(nameof(SePuedeAvanzarADatosPago));
            }
        }
        private bool clienteTienePeluqueria;
        public bool ClienteTienePeluqueria {
            get { return clienteTienePeluqueria; }
            set {
                if (SetProperty(ref clienteTienePeluqueria, value) && value)
                {
                    ClienteEsAlumna = false;
                    ClienteEsPublico = false;
                }
                OnPropertyChanged(nameof(SePuedeAvanzarADatosPago));
            }
        }
        // Nesto#555 (sugerencia 770 de Paloma): alumna de cursos y eventos. La API la graba con estado 10 (Alumna) y
        // vendedor NV; aquí solo se marca. Excluyente con estética, peluquería y público.
        private bool clienteEsAlumna;
        public bool ClienteEsAlumna
        {
            get { return clienteEsAlumna; }
            set
            {
                if (SetProperty(ref clienteEsAlumna, value) && value)
                {
                    ClienteEsPublico = false;
                    ClienteTieneEstetica = false;
                    ClienteTienePeluqueria = false;
                }
                OnPropertyChanged(nameof(SePuedeAvanzarADatosPago));
            }
        }
        // Nesto#555 (Laura, comentario 411): público final (profesional de otro sector que pide factura). La API lo graba
        // con estado 8 y vendedor NV. Excluyente con estética, peluquería y alumna.
        private bool clienteEsPublico;
        public bool ClienteEsPublico
        {
            get { return clienteEsPublico; }
            set
            {
                if (SetProperty(ref clienteEsPublico, value) && value)
                {
                    ClienteEsAlumna = false;
                    ClienteTieneEstetica = false;
                    ClienteTienePeluqueria = false;
                }
                OnPropertyChanged(nameof(SePuedeAvanzarADatosPago));
            }
        }
        private string clienteVendedorEstetica;
        public string ClienteVendedorEstetica
        {
            get { return clienteVendedorEstetica; }
            set { SetProperty(ref clienteVendedorEstetica, value); }
        }
        private string clienteVendedorPeluqueria;
        public string ClienteVendedorPeluqueria
        {
            get { return clienteVendedorPeluqueria; }
            set {
                SetProperty(ref clienteVendedorPeluqueria, value);
                OnPropertyChanged(nameof(VendedorPeluqueriaMostrar));
            }
        }
        public bool EsCreandoContacto
        {
            get => ClienteEsContacto && !EsUnaModificacion;
        }
        public bool EstaOcupado { get; set; }
        private bool esUnaModificacion = false;
        public bool EsUnaModificacion { 
            get => esUnaModificacion;
            set { 
                SetProperty(ref esUnaModificacion, value);
                OnPropertyChanged(nameof(EsCreandoContacto));
                OnPropertyChanged(nameof(EsAlta)); // Nesto#643
                OnPropertyChanged(nameof(MostrarOrigenEnDatosGenerales)); // Nesto#523
                OnPropertyChanged(nameof(PideClienteAnterior)); // NestoAPI#876
                DireccionFiscal.NotificarEsAlta(); // corte 1 del 19/11/26: la regla del CP depende de si es un alta
                NotificarEntregaEnOtraDireccion();
                NotificarSePuedeCrearCliente(); // Nesto#480
            }
        }

        private void NotificarEntregaEnOtraDireccion()
        {
            OnPropertyChanged(nameof(PuedeIndicarEntregaEnOtraDireccion));
            OnPropertyChanged(nameof(HayDireccionEntrega));
            NotificarSePuedeCrearCliente();
        }
        private bool formaPagoEfectivo;
        public bool FormaPagoEfectivo
        {
            get { return formaPagoEfectivo; }
            set { SetProperty(ref formaPagoEfectivo, value); }
        }
        private bool formaPagoRecibo;
        public bool FormaPagoRecibo
        {
            get { return formaPagoRecibo; }
            set { SetProperty(ref formaPagoRecibo, value); }
        }
        private bool formaPagoTarjeta = true;
        public bool FormaPagoTarjeta
        {
            get { return formaPagoTarjeta; }
            set { SetProperty(ref formaPagoTarjeta, value); }
        }
        private bool nifValidado = false;
        public bool NifValidado {
            get { return nifValidado; }
            set {
                SetProperty(ref nifValidado, value);
                OnPropertyChanged(nameof(NifSinValidar));
                OnPropertyChanged(nameof(NombreIsEnabled));
            }
        }
        public bool NifSinValidar
        {
            get { return !NifValidado || string.IsNullOrWhiteSpace(ClienteNif); }
        }
        // NestoAPI#388: el censo de la AEAT no ha podido decirnos la razón social (certificado
        // caducado), así que el nombre lo tiene que escribir el usuario aunque sea un CIF.
        private bool nombreLoDebeEscribirElUsuario;
        public bool NombreLoDebeEscribirElUsuario
        {
            get { return nombreLoDebeEscribirElUsuario; }
            set
            {
                // Solo se refresca la vista si el valor cambia de verdad: al teclear el NIF esto
                // se pone a false en cada pulsación y no debe generar notificaciones de más.
                if (SetProperty(ref nombreLoDebeEscribirElUsuario, value))
                {
                    OnPropertyChanged(nameof(NombreIsEnabled));
                }
            }
        }
        public bool NombreIsEnabled
        {
            get
            {
                // NestoAPI#355: cliente extranjero → el nombre siempre editable (no hay censo AEAT que rellene el nombre).
                // NestoAPI#388: certificado de la AEAT caducado → tampoco hay censo que lo rellene, así que se desbloquea.
                return EsPaisExtranjero || NombreLoDebeEscribirElUsuario || NifValidado || string.IsNullOrWhiteSpace(ClienteNif) || (!string.IsNullOrWhiteSpace(ClienteNif) && "0123456789ZYX".Contains(ClienteNif.Trim().ToUpper()[0])) ||(ClienteEsContacto && EsUnaModificacion);
            }
        }
        private WizardPage paginaActual;
        public WizardPage PaginaActual {
            get
            {
                return paginaActual;
            }
            set
            {
                if (paginaActual?.Name == DATOS_FISCALES && value?.Name == DATOS_GENERALES)
                {
                    Task a = GoToDatosGenerales();
                    a.ContinueWith((t1)=>{
                        if (NifValidado)
                        {
                            PaginaAnterior = paginaActual;
                            SetProperty(ref paginaActual, value);
                        }
                    });
                    
                } else if (paginaActual?.Name == DATOS_GENERALES && value?.Name == DATOS_COMISIONES)
                {
                    Task a = GoToDatosComisiones();
                    a.ContinueWith((t1) => {
                        if (DatosGeneralesValidados)
                        {
                            PaginaAnterior = paginaActual;
                            SetProperty(ref paginaActual, value);
                        }
                    });
                } else if (paginaActual?.Name == DATOS_PAGO && value?.Name==DATOS_CONTACTO)
                {
                    Task a = GoToDatosContacto();
                    a.ContinueWith((t1) =>
                    {
                        if (ClienteDatosPagoValidados)
                        {
                            PaginaAnterior = paginaActual;
                            SetProperty(ref paginaActual, value);
                        }
                    });
                }
                else
                {
                    PaginaAnterior = paginaActual;
                    SetProperty(ref paginaActual, value);
                }
                
            }
        }
        public WizardPage PaginaAnterior { get; set; }
        private ObservableCollection<PersonaContactoDTO> personasContacto;
        public ObservableCollection<PersonaContactoDTO> PersonasContacto
        {
            get { return personasContacto; }
            set { SetProperty(ref personasContacto, value); }
        }
        public bool SePuedeAvanzarADatosGenerales
        {
            get
            {
                // NestoAPI#876: con «Cambio de forma fiscal», sin el número de cliente anterior no se sigue (la API lo exige)
                if (PideClienteAnterior && ClienteAnterior == null)
                {
                    return false;
                }
                // NestoAPI#355: cliente extranjero → basta con el nombre (no se valida el NIF contra la AEAT).
                if (EsPaisExtranjero)
                {
                    return !string.IsNullOrWhiteSpace(ClienteNombre);
                }
                return (!NombreIsEnabled && !string.IsNullOrWhiteSpace(ClienteNif)) || (NombreIsEnabled && !string.IsNullOrWhiteSpace(ClienteNombre));
            }
        }
        private string _titulo;
        public string Titulo
        {
            get => _titulo;
            set => SetProperty(ref _titulo, value);
        }
        public string VendedorPeluqueriaMostrar
        {
            get {
                return ClienteVendedorPeluqueria ?? ClienteVendedorEstetica + "*";
            }
        }
        public bool SePuedeAvanzarADatosPago
        {
            get
            {
                if (ClienteTieneEstetica || ClienteTienePeluqueria || ClienteEsAlumna || ClienteEsPublico)
                {
                    return true;
                }

                // Issue #315: Permitir avanzar sin marcar ninguna a usuarios de TiendaOnline o Dirección
                return Configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.TIENDA_ON_LINE)
                    || Configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION);
            }
        }
        #endregion

        #region "Comandos"
        public ICommand AbrirModuloCommand { get; private set; }
        private void OnAbrirModulo()
        {
            Navegacion.RequestNavigate("MainRegion", "CrearClienteView");
        }

        public ICommand AbrirModelo347Command { get; private set; }
        private void OnAbrirModelo347()
        {
            Navegacion.RequestNavigate("MainRegion", "Modelo347View");
        }

        // Nesto#419: ventana de Extracto de Cliente (v1 = consultar pendientes + liquidar)
        public ICommand AbrirExtractoClienteCommand { get; private set; }
        private void OnAbrirExtractoCliente()
        {
            Navegacion.RequestNavigate("MainRegion", "ExtractoClienteView");
        }

        // Nesto#417: clientes con NIF incorrecto para Verifactu, con corrección rápida
        public ICommand AbrirNifIncorrectosCommand { get; private set; }
        private void OnAbrirNifIncorrectos()
        {
            Navegacion.RequestNavigate("MainRegion", "ClientesNifIncorrectosView");
        }

        // Nesto#442: mantenimiento de códigos postales, solo Dirección y Tienda online
        public ICommand AbrirCodigosPostalesCommand { get; private set; }
        private bool CanAbrirCodigosPostales()
        {
            return Configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION)
                || Configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.TIENDA_ON_LINE);
        }
        private void OnAbrirCodigosPostales()
        {
            Navegacion.RequestNavigate("MainRegion", "MantenimientoCodigosPostalesView");
        }

        // Nesto#584 (NestoAPI#763): horarios preferibles sacados de los comentarios, por revisar
        // Revisión 30/10: solo Administración, Almacén, Dirección e Informática (la pestaña «Horario preferible» de la ficha sigue para todos)
        public ICommand AbrirHorariosPorRevisarCommand { get; private set; }
        private bool CanAbrirHorariosPorRevisar()
        {
            return Configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ADMINISTRACION)
                || Configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ALMACEN)
                || Configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION)
                || Configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.INFORMATICA);
        }

        // NestoAPI#623 corte 4: importar el fichero de leads de Meta (los mismos grupos que el endpoint)
        public ICommand AbrirImportarLeadsMetaCommand { get; private set; }
        public bool PuedeImportarLeadsMeta => ImportarLeadsMetaViewModel.PuedeVer(Configuracion);

        // NestoAPI#591 y Nesto#517: mantenimiento de eventos (cada tienda, Tienda online, Administración, Dirección, Informática).
        // Nesto#619 (sugerencia 1021 de Sancho, Carlos 04/11/26): la pantalla la ven todos; los que no la mantienen, de consulta
        // (ven eventos e inscritos e inscriben a sus clientes).
        public bool PuedeVerEventos => MantenimientoEventosViewModel.PuedeVer(Configuracion);
        public bool PuedeMantenerEventos => MantenimientoEventosViewModel.PuedeMantener(Configuracion);
        public ICommand AbrirEventosCommand { get; private set; }
        private void OnAbrirEventos()
        {
            Navegacion.RequestNavigate("MainRegion", "MantenimientoEventosView");
        }

        // NestoAPI#591: lista de señales de eventos (Administración; también Tienda online, Dirección e Informática)
        public bool PuedeVerSenalesEventos => SenalesEventosViewModel.PuedeVer(Configuracion);
        public ICommand AbrirSenalesEventosCommand { get; private set; }
        private void OnAbrirSenalesEventos()
        {
            Navegacion.RequestNavigate("MainRegion", "SenalesEventosView");
        }

        // NestoAPI#918 corte 3: «Club Oro y Platino» (propuestas por aprobar y miembros)
        public ICommand AbrirClubOroPlatinoCommand { get; private set; }

        // Sugerencia 1765 (Sancho, Carlos 22/12/26): hasta que el club entra en vigor (01/01/27) la pantalla solo sale en el menú a quien
        // aprueba y a Dirección e Informática; desde ese día, a todos. Lo decide la API (GET api/Club/PuedeAprobar). Mientras no se sabe,
        // o si la lectura falla, no se enseña. Lo pide la cinta UNA vez (ClienteMenuBar), no cada alta de cliente.
        private IServicioClubOroPlatino ServicioClub { get; }
        private bool _puedeVerClub;
        public bool PuedeVerClub
        {
            get => _puedeVerClub;
            private set
            {
                if (SetProperty(ref _puedeVerClub, value))
                {
                    (AbrirClubOroPlatinoCommand as RelayCommand)?.NotifyCanExecuteChanged();
                }
            }
        }

        public async Task CargarPermisoClub()
        {
            if (ServicioClub == null)
            {
                return;
            }
            try
            {
                PermisoClubModel permiso = await ServicioClub.LeerPermiso(Constantes.Empresas.EMPRESA_DEFECTO);
                PuedeVerClub = permiso != null && permiso.SeEnsenaLaPantalla;
            }
            catch (Exception)
            {
                PuedeVerClub = false; // sin respuesta de la API no se enseña: es lo que pidió la 1765
            }
        }

        public ICommand AnnadirPersonaContactoCommand { get; private set; }
        private void OnAnnadirPersonaContacto()
        {
            PersonasContacto.Add(new PersonaContactoDTO());
        }
        public ICommand BorrarPersonaContactoCommand { get; private set; }
        private void OnBorrarPersonaContacto(PersonaContactoDTO persona)
        {
            PersonasContacto.Remove(persona);
        }

        /// <summary>
        /// Sugerencia 1687: lo lanza la casilla «Facturación Electrónica» al hacer clic (la casilla ya ha cambiado el valor), nunca al
        /// cargar los datos. Si se acaba de marcar en una persona que perdería su cargo, se pregunta con «No» por defecto y, con «No»,
        /// la casilla vuelve a quedar sin marcar.
        /// </summary>
        public ICommand MarcarFacturacionElectronicaCommand { get; private set; }
        internal void OnMarcarFacturacionElectronica(PersonaContactoDTO persona)
        {
            if (persona == null || !persona.FacturacionElectronica || !ReglaCargoFacturacionElectronica.HayQuePreguntar(persona))
            {
                return;
            }
            if (!DialogService.ShowConfirmationAnswer(ReglaCargoFacturacionElectronica.TITULO, ReglaCargoFacturacionElectronica.Mensaje(persona), porDefectoNo: true))
            {
                persona.FacturacionElectronica = false;
            }
        }
        public ICommand CrearClienteCommand { get; private set; }
        /// <summary>
        /// NestoAPI#541: si la API no guarda porque el cambio de días cierra un día con pedidos ya en picking,
        /// se pregunta «¿Avisamos a almacén?». Sí → se repite el PUT confirmado (la API guarda y manda el correo
        /// a almacén). No → null: no se guarda nada y la ficha se queda como está.
        /// </summary>
        internal async Task<Clientes> ModificarClienteConfirmandoDiasConPicking(ClienteCrear cliente)
        {
            try
            {
                return await Servicio.ModificarCliente(cliente);
            }
            catch (DiasEnServirConPickingException ex)
            {
                if (!DialogService.ShowConfirmationAnswer(DiasEnServirConPickingException.TITULO, ex.Message))
                {
                    DialogService.ShowNotification(DiasEnServirConPickingException.TITULO, "El cambio de días no se ha guardado.");
                    return null;
                }
                cliente.ConfirmarDiasEnServirConPicking = true;
                return await Servicio.ModificarCliente(cliente);
            }
        }

        private async void OnCrearCliente()
        {
            // Nesto#480: guarda dura de cliente. La de verdad la hace el servidor (NestoAPI#499) cuando
            // el parámetro ExigirDireccionVerificadaAlta está encendido; esta es para que el usuario vea
            // qué le pasa aquí, y no un error del servidor al final del asistente.
            if (!SePuedeCrearCliente)
            {
                DialogService.ShowError(MotivoNoSePuedeCrearCliente);
                return;
            }

            // Issue #315: Si no marcó estética ni peluquería, asignar vendedor por defecto
            // (Nesto#555: alumna y público tampoco tienen vendedor; la API pone estado y NV de todas formas)
            string vendedorEstetica = ClienteVendedorEstetica;
            string vendedorPeluqueria = ClienteVendedorPeluqueria;
            if (!ClienteTieneEstetica && !ClienteTienePeluqueria)
            {
                vendedorEstetica = Constantes.Vendedores.VENDEDOR_POR_DEFECTO;
                vendedorPeluqueria = Constantes.Vendedores.VENDEDOR_POR_DEFECTO;
            }

            NormalizarCodigoPostal(); // NestoAPI#596
            ClienteCrear cliente = new ClienteCrear
            {
                Cliente = ClienteNumero,
                CodigoPostal = ClienteCodigoPostal,
                Comentarios = ClienteComentarios,
                ComentariosPicking = ClienteComentariosPicking,
                ComentariosRuta = ClienteComentariosRuta,
                DiasEnServir = DiasEnServir,
                Direccion = ClienteDireccion,
                DireccionVerificada = DireccionVerificadaPorGoogle, // Nesto#480 / NestoAPI#499
                Empresa = ClienteEmpresa,
                EsContacto = ClienteEsContacto,
                Estado = ClienteEstado,
                Estetica = ClienteTieneEstetica,
                Peluqueria = ClienteTienePeluqueria,
                Alumna = ClienteEsAlumna, // Nesto#555
                Publico = ClienteEsPublico,
                FormaPago = ClienteFormaPago,
                Iban = FormaPagoRecibo ? ClienteIban : "",
                Nif = ClienteNif,
                Pais = ClientePais,
                PaisDireccion = ClientePaisDireccion, // Incidencia 1762: el CP es del país de la dirección, no del fiscal
                Nombre = ClienteNombre,
                PersonasContacto = PersonasContacto,
                PlazosPago = ClientePlazosPago,
                Poblacion = ClientePoblacion,
                Provincia = ClienteProvincia,
                Ruta = ClienteRuta,
                Telefono = ClienteTelefono,
                VendedorEstetica = vendedorEstetica,
                VendedorPeluqueria = vendedorPeluqueria,
                Usuario = Configuracion.usuario,
                Origen = ClienteOrigen, // Nesto#523
                ClienteAnterior = ClienteAnteriorParaAlta, // NestoAPI#876
                CopiarDelAnterior = EsUnaModificacion ? null : CopiarDelAnteriorParaAlta // NestoAPI#876 (corte nuevo)
            };

            if (EsUnaModificacion)
            {
                // NestoAPI#874 corte 2: «¿Qué es?» también al modificar; sin tipo elegido no viaja nada y la API conserva lo guardado.
                string motivoQueEs = DireccionFiscal.RellenarQueEsAlModificar(cliente);
                if (motivoQueEs != null)
                {
                    DialogService.ShowError(motivoQueEs);
                    return;
                }
                // «Quitar» (Carlos 20/11/26): la API borra la guardada
                cliente.QuitarDireccion2 = DireccionFiscal.QuitarDireccion2Pedido
                    || (DireccionFiscal.TeniaDireccion2 && string.IsNullOrEmpty(DireccionFiscal.TipoLugar));
            }
            else
            {
                // Nesto#643 (NestoAPI#874): número propio (la API lo vuelve a comprobar) y «¿Qué es?» (compone la Dirección 2).
                DireccionFiscal.RellenarNumeroYQueEs(cliente);
                // 19/11/26: «La entrega es en otra dirección» → la API crea además el contacto de entrega.
                if (HayDireccionEntrega)
                {
                    cliente.DireccionEntrega = DireccionEntrega.ParaEntrega();
                }
            }

            try
            {
                if (EsUnaModificacion)
                {
                    cliente.Contacto = ClienteContacto;
                    Clientes clienteCreado = await ModificarClienteConfirmandoDiasConPicking(cliente);
                    if (clienteCreado == null)
                    {
                        return; // NestoAPI#541: el usuario no quiso avisar a almacén; nada guardado, la ficha sigue abierta
                    }
                    DialogService.ShowNotification("Cliente Modificado", "Se ha modificado correctamente el cliente " + clienteCreado.Nº_Cliente.Trim() + "/" + clienteCreado.Contacto.Trim());
                    Messenger.Send(new ClienteCreadoMensaje(clienteCreado));
                } else
                {
                    Clientes clienteCreado = await Servicio.CrearCliente(cliente);
                    if (clienteCreado!=null)
                    {
                        DialogService.ShowNotification("Cliente Creado", MensajeClienteCreado(clienteCreado, cliente.DireccionEntrega != null)
                            + TextoClienteAnteriorCreado(clienteCreado) // NestoAPI#876
                            + ReglasPantallaCambioFiscal.TextoCopiaEnElAlta(clienteCreado.CopiadoDelAnterior, clienteCreado.AvisoCopiaClienteAnterior));
                        await ReleerFichaTrasCopiarAsync(clienteCreado, cliente.CopiarDelAnterior != null); // NestoAPI#876 (corte nuevo)
                        Messenger.Send(new ClienteCreadoMensaje(clienteCreado));
                        await OfrecerCopiarDatosDelPrincipal(clienteCreado);
                        await OfrecerPasarPedidosDelAnteriorAsync(clienteCreado, cliente.ClienteAnterior); // NestoAPI#876 (corte nuevo)
                    }
                }
                
                Navegacion.CerrarVistaActiva("MainRegion");
            } catch (Exception ex)
            {
                DialogService.ShowError(ex.Message);
            }
        }

        /// <summary>
        /// NestoAPI#876: lo que la respuesta del alta dice del cliente anterior («. Cliente anterior: 12345» y el aviso, p. ej. el mismo NIF);
        /// vacío si no trae nada (sin ese origen o con la API vieja).
        /// </summary>
        internal static string TextoClienteAnteriorCreado(Clientes creado)
        {
            string texto = string.IsNullOrWhiteSpace(creado?.ClienteAnterior) ? string.Empty : ". Cliente anterior: " + creado.ClienteAnterior.Trim();
            if (!string.IsNullOrWhiteSpace(creado?.AvisoClienteAnterior))
            {
                texto += "\n\n" + creado.AvisoClienteAnterior.Trim();
            }
            return texto;
        }

        /// <summary>
        /// NestoAPI#876 (corte nuevo): la ficha que devuelve el alta es la de ANTES de copiar; si se ha copiado algo, se vuelve a leer y se
        /// ponen en el cliente creado el estado, la ruta y los comentarios de ahora (lo que reciben las demás pantallas). Nunca rompe.
        /// </summary>
        internal async Task ReleerFichaTrasCopiarAsync(Clientes clienteCreado, bool seHaPedidoCopiar)
        {
            if (!seHaPedidoCopiar || clienteCreado?.CopiadoDelAnterior == null || !clienteCreado.CopiadoDelAnterior.Any())
            {
                return;
            }
            try
            {
                ClienteCrear releida = await Servicio.LeerClienteCrear(clienteCreado.Empresa?.Trim(), clienteCreado.Nº_Cliente?.Trim(), clienteCreado.Contacto?.Trim());
                if (releida == null)
                {
                    return;
                }
                if (releida.Estado.HasValue)
                {
                    clienteCreado.Estado = releida.Estado;
                }
                if (!string.IsNullOrWhiteSpace(releida.Ruta))
                {
                    clienteCreado.Ruta = releida.Ruta;
                }
                if (releida.Comentarios != null)
                {
                    clienteCreado.Comentarios = releida.Comentarios;
                }
            }
            catch
            {
                // Es para que las demás pantallas tengan lo copiado; si no se puede leer, se quedan con lo del alta
            }
        }

        /// <summary>
        /// NestoAPI#876 (corte nuevo): si el cliente anterior tiene pedidos pendientes, se pregunta si se pasan al nuevo (diálogo con
        /// casillas; antes, el ensayo dice qué cambiaría). Nunca rompe el alta.
        /// </summary>
        internal async Task OfrecerPasarPedidosDelAnteriorAsync(Clientes clienteCreado, string clienteAnteriorEnviado)
        {
            string anterior = string.IsNullOrWhiteSpace(clienteCreado?.ClienteAnterior) ? clienteAnteriorEnviado?.Trim() : clienteCreado.ClienteAnterior.Trim();
            if (ServicioCambioFiscal == null || string.IsNullOrWhiteSpace(anterior) || string.IsNullOrWhiteSpace(clienteCreado?.Nº_Cliente))
            {
                return;
            }
            try
            {
                CopiaCambioFiscalModel previa = await ServicioCambioFiscal.Previa(clienteCreado.Empresa?.Trim(), anterior, clienteCreado.Nº_Cliente.Trim());
                List<PedidoPendienteCambioFiscalModel> pendientes = previa?.PedidosPendientes ?? new List<PedidoPendienteCambioFiscalModel>();
                if (!pendientes.Any())
                {
                    return;
                }
                _ = await DialogService.ShowDialogAsync(CambioFiscalPedidosDialogViewModel.NOMBRE, new ParametrosDialogo
                {
                    { "empresa", clienteCreado.Empresa?.Trim() },
                    { "clienteAnterior", anterior },
                    { "clienteNuevo", clienteCreado.Nº_Cliente.Trim() },
                    { "pedidos", pendientes }
                });
            }
            catch (Exception ex)
            {
                DialogService.ShowError($"El cliente se ha creado, pero no se han podido mirar los pedidos pendientes del cliente {anterior}: {ex.Message}");
            }
        }

        /// <summary>
        /// El aviso del alta. Con dirección de entrega, la API devuelve el principal con su ContactoDefecto apuntando al contacto de entrega.
        /// </summary>
        internal static string MensajeClienteCreado(Clientes creado, bool conDireccionEntrega)
        {
            string principal = creado.Nº_Cliente?.Trim() + "/" + creado.Contacto?.Trim();
            string entrega = creado.ContactoDefecto?.Trim();
            if (!conDireccionEntrega || string.IsNullOrEmpty(entrega) || entrega == creado.Contacto?.Trim())
            {
                return "Se ha creado correctamente el cliente " + principal;
            }
            return "Se ha creado correctamente el cliente " + principal + " (dirección fiscal) y su dirección de entrega, el contacto "
                + creado.Nº_Cliente?.Trim() + "/" + entrega + ", que queda como entrega por defecto";
        }

        /// <summary>
        /// Nesto#460 / NestoAPI#438: al crear un CONTACTO de un cliente existente, ofrecer traerse
        /// las personas de contacto y los CCC del principal. Es lo que antes el vendedor pedía a
        /// administración por correo y se copiaba a mano. Solo aplica a contactos nuevos: un
        /// cliente nuevo no tiene principal del que copiar, y en una modificación no pinta nada.
        /// La copia la hace el servidor y es idempotente: aceptar dos veces no duplica.
        /// </summary>
        private async Task OfrecerCopiarDatosDelPrincipal(Clientes clienteCreado)
        {
            if (!ClienteEsContacto)
            {
                return;
            }
            if (!DialogService.ShowConfirmationAnswer("Copiar datos del principal",
                "¿Desea copiar las personas de contacto y los CCC del contacto principal al nuevo contacto?"))
            {
                return;
            }
            try
            {
                string resumen = await Servicio.CopiarDatosDelPrincipal(
                    clienteCreado.Empresa?.Trim(), clienteCreado.Nº_Cliente?.Trim(), clienteCreado.Contacto?.Trim());
                DialogService.ShowNotification("Datos copiados", resumen);
            }
            catch (Exception ex)
            {
                // El contacto YA está creado: el fallo de la copia no debe parecer un fallo del alta.
                DialogService.ShowError("El contacto se ha creado, pero no se han podido copiar los datos del principal: " + ex.Message);
            }
        }
        #endregion
        public ICommand LimpiarDireccionCommand { get; private set; }

        /// <summary>Nesto#480: borra la dirección fiscal elegida para poder buscar otra (lo hace su bloque).</summary>
        public ICommand LimpiarDireccionCalleNumeroCommand { get; private set; }

        /// <summary>Nesto#480: la vista devuelve el foco al campo de dirección al borrarla.</summary>
        public event EventHandler FocoEnDireccionSolicitado;

        // Nesto#490 (4C.4): IReceptorNavegacion reutiliza la pestaña abierta, como hacía IsNavigationTarget = true.
        // Mismas claves que con Prism; GetValue<object> devuelve null si no vienen, como su indexador.
        public async void AlLlegar(ParametrosNavegacion parametros)
        {
            if (parametros == null || parametros.Count == 0)
            {
                return;
            }
            
            if (parametros.GetValue<object>("empresaParameter") != null &&
                parametros.GetValue<object>("clienteParameter") != null &&
                parametros.GetValue<object>("contactoParameter") != null)
            {
                string empresa = parametros.GetValue<object>("empresaParameter").ToString();
                string cliente = parametros.GetValue<object>("clienteParameter").ToString();
                string contacto = parametros.GetValue<object>("contactoParameter").ToString();
                EsUnaModificacion = true;

                ClienteCrear clienteCrear = await Servicio.LeerClienteCrear(empresa, cliente, contacto);

                Titulo = String.Format("Editar Cliente {1}/{2}", empresa, cliente, contacto);

                ClienteEmpresa = clienteCrear.Empresa;
                ClienteNumero = clienteCrear.Cliente;
                ClienteContacto = clienteCrear.Contacto;

                ClienteComentarios = clienteCrear.Comentarios;
                ClienteComentariosPicking = clienteCrear.ComentariosPicking;
                ClienteComentariosRuta = clienteCrear.ComentariosRuta;
                DiasEnServir = clienteCrear.DiasEnServir;
                ClienteEsContacto = clienteCrear.EsContacto;
                ClienteNif = clienteCrear.Nif;
                ClientePais = string.IsNullOrWhiteSpace(clienteCrear.Pais) ? "ES" : clienteCrear.Pais;
                ClienteNombre = clienteCrear.Nombre;
                ClienteDireccion = clienteCrear.Direccion;
                DireccionFiscal.CargarQueEs(clienteCrear, clienteCrear.Direccion2, clienteCrear.Direccion); // NestoAPI#874 corte 2
                ClienteCodigoPostal = clienteCrear.CodigoPostal;
                ClienteTelefono = clienteCrear.Telefono;
                ClienteVendedorEstetica = clienteCrear.VendedorEstetica;
                ClienteVendedorPeluqueria = clienteCrear.VendedorPeluqueria;
                ClienteTieneEstetica = clienteCrear.Estetica;
                ClienteTienePeluqueria = clienteCrear.Peluqueria;
                ClienteFormaPago = clienteCrear.FormaPago;
                ClientePlazosPago = clienteCrear.PlazosPago;
                FormaPagoEfectivo = clienteFormaPago == Constantes.FormasPago.EFECTIVO;
                FormaPagoTarjeta = clienteFormaPago == Constantes.FormasPago.TARJETA;
                FormaPagoRecibo = clienteFormaPago == Constantes.FormasPago.RECIBO;
                ClienteIban = clienteCrear.Iban;
                await PrecargarOrigenAsync(empresa, cliente, clienteCrear.Origen); // Nesto#523
                PersonasContacto = new ObservableCollection<PersonaContactoDTO>();
                foreach (var persona in clienteCrear.PersonasContacto)
                {
                    PersonasContacto.Add(persona);
                }
                await GoToDatosGenerales();
            }

            if (parametros.GetValue<object>("nifParameter") != null &&
                parametros.GetValue<object>("nombreParameter") != null)
            {
                ClienteNif = parametros.GetValue<object>("nifParameter").ToString();
                ClienteNombre = parametros.GetValue<object>("nombreParameter").ToString();
                await GoToDatosGenerales();
            }

            RellenarAltaDesdeBusqueda(parametros);
        }

        /// <summary>
        /// Sugerencia 1538: «Dar de alta un cliente nuevo» desde el selector de clientes que no ha encontrado a nadie trae lo buscado
        /// (teléfono, correo o nombre: <see cref="ControlesUsuario.AltaClienteDesdeBusqueda"/>). Solo en un alta (la pestaña se
        /// reutiliza: si está modificando un cliente no se toca) y solo en los campos vacíos (no pisa lo que ya estuviera escribiendo).
        /// </summary>
        internal void RellenarAltaDesdeBusqueda(ParametrosNavegacion parametros)
        {
            if (parametros == null || EsUnaModificacion)
            {
                return;
            }
            string telefono = parametros.GetValue<object>(ControlesUsuario.AltaClienteDesdeBusqueda.PARAMETRO_TELEFONO)?.ToString();
            string correo = parametros.GetValue<object>(ControlesUsuario.AltaClienteDesdeBusqueda.PARAMETRO_CORREO)?.ToString();
            string nombre = parametros.GetValue<object>(ControlesUsuario.AltaClienteDesdeBusqueda.PARAMETRO_NOMBRE)?.ToString();
            if (!string.IsNullOrWhiteSpace(telefono) && string.IsNullOrWhiteSpace(ClienteTelefono))
            {
                ClienteTelefono = telefono.Trim();
            }
            if (!string.IsNullOrWhiteSpace(nombre) && string.IsNullOrWhiteSpace(ClienteNombre))
            {
                ClienteNombre = nombre.Trim();
            }
            if (!string.IsNullOrWhiteSpace(correo))
            {
                if (PersonasContacto == null)
                {
                    PersonasContacto = new ObservableCollection<PersonaContactoDTO>();
                }
                PersonaContactoDTO primera = PersonasContacto.FirstOrDefault();
                if (primera == null)
                {
                    PersonasContacto.Add(new PersonaContactoDTO { CorreoElectronico = correo.Trim() });
                }
                else if (string.IsNullOrWhiteSpace(primera.CorreoElectronico))
                {
                    // Se sustituye (no se cambia la propiedad): PersonaContactoDTO no avisa de sus cambios y la rejilla no lo vería
                    PersonasContacto[0] = new PersonaContactoDTO
                    {
                        Numero = primera.Numero,
                        Nombre = primera.Nombre,
                        CorreoElectronico = correo.Trim(),
                        FacturacionElectronica = primera.FacturacionElectronica,
                        Cargo = primera.Cargo, // sugerencia 1687: la copia sigue sabiendo su cargo
                        CargoDescripcion = primera.CargoDescripcion
                    };
                }
            }
        }

        /// <summary>
        /// Al pasar de «Datos generales»: las dos direcciones (la fiscal y, si se ha marcado, la de entrega) se validan con la API por el
        /// mismo núcleo (<see cref="BloqueDireccionAlta.ValidarAsync"/>). Los vendedores salen solo de la fiscal.
        /// </summary>
        // Público para poder esperarlo en los tests (NestoAPI#596).
        public async Task GoToDatosComisiones()
        {
            RespuestaDatosGeneralesClientes respuesta = await DireccionFiscal.ValidarAsync(DialogService, ClienteNumero);
            if (respuesta != null && (!esUnaModificacion || ClienteCodigoPostal != respuesta.CodigoPostal))
            {
                ClienteVendedorEstetica = respuesta.VendedorEstetica;
                ClienteVendedorPeluqueria = respuesta.VendedorPeluqueria;
            }
            if (!ClienteDireccionValidada || !HayDireccionEntrega)
            {
                return;
            }

            DireccionEntrega.DireccionValidada = false;
            if (!DireccionEntrega.HayDireccion)
            {
                DialogService.ShowError(DireccionEntrega.MotivoNoSePuedeCrear);
                return;
            }
            // El teléfono de la fiscal ya se ha avisado si lo tiene otro cliente: no se repite.
            bool mismoTelefono = string.Equals(DireccionEntrega.Telefono?.Trim(), ClienteTelefono?.Trim(), StringComparison.OrdinalIgnoreCase);
            _ = await DireccionEntrega.ValidarAsync(DialogService, ClienteNumero, avisarMismoTelefono: !mismoTelefono);
        }

        /// <summary>Se puede pasar de «Datos generales»: la fiscal validada y, si se ha marcado, también la de entrega.</summary>
        public bool DatosGeneralesValidados => ClienteDireccionValidada && (!HayDireccionEntrega || DireccionEntrega.DireccionValidada);
        private async Task GoToDatosGenerales()
        {
            if (EsUnaModificacion && ClienteEsContacto)
            {
                nifValidado = true;
            }
            if (NifValidado)
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(ClienteNif))
            {
                ClienteEstado = 5;
                ClienteNombre = ClienteNombre?.ToUpper().Trim();
                NifValidado = true;
                return;
            }

            // Retención por NIF incorrecto (NestoAPI, 16/12/26): con el país en España y un NIF que no tiene la forma de uno español, se
            // pide el país que expidió el documento en vez de preguntarlo al censo (que lo daría por incorrecto y retendría sus pedidos).
            string motivoNifPais = ReglaNifPaisAlta.Motivo(ClienteNif, ClientePais);
            if (motivoNifPais != null)
            {
                DialogService.ShowError(motivoNifPais);
                return;
            }

            // NestoAPI#355: cliente extranjero → el NIF-IVA no se valida contra el censo español;
            // se acepta tal cual con el nombre introducido (la validez fiscal la lleva #354/#339).
            // Estado 8 = no profesional / público final (los extranjeros se dan de alta así, no como
            // "primera visita" 5, que era heredado por error de la rama del "sin NIF").
            if (EsPaisExtranjero)
            {
                ClienteNombre = ClienteNombre?.ToUpper().Trim();
                ClienteEstado = 8;
                NifValidado = true;
                return;
            }

            if (!NombreIsEnabled)
            {
                ClienteNombre = "UNDEFINED";
            }

            try
            {
                RespuestaNifNombreCliente respuesta = await Servicio.ValidarNif(ClienteNif, ClienteNombre);
                if (respuesta.NifFormateado != "UNDEFINED")
                {
                    ClienteNif = respuesta.NifFormateado;
                }

                // NestoAPI#388: el certificado de la AEAT está caducado y el nombre lo tenía que
                // traer el censo (persona jurídica, campo bloqueado). No hay razón social que
                // adoptar: se desbloquea el campo, se avisa y NO se pasa de página — el usuario
                // escribe el nombre y vuelve a darle a siguiente.
                if (respuesta.NombreLoDebeEscribirElUsuario)
                {
                    NombreLoDebeEscribirElUsuario = true;
                    ClienteNombre = string.Empty;
                    NifValidado = false;
                    DialogService.ShowError("No se ha podido consultar el nombre en Hacienda (el certificado de la AEAT está caducado). Escriba usted el nombre fiscal del cliente y pulse siguiente de nuevo.");
                    return;
                }

                // NestoAPI#388: el censo ha vuelto a contestar (certificado renovado importado),
                // así que el nombre vuelve a ponerlo Hacienda y el campo a esconderse. Sin esto,
                // un Nesto abierto desde antes de la renovación se quedaría mandando a la AEAT el
                // nombre tecleado a mano, que casi nunca coincide literalmente con el censal.
                NombreLoDebeEscribirElUsuario = false;
                ClienteNombre = respuesta.NombreFormateado;
                ClienteEsContacto = respuesta.ExisteElCliente;
                if (respuesta.ExisteElCliente)
                {
                    ClienteEmpresa = respuesta.Empresa;
                    ClienteNumero = respuesta.NumeroCliente;
                    ClienteContacto = respuesta.Contacto;
                    if (respuesta.EstadoCliente < 0)
                    {
                        ClienteEstado = 0;
                    }
                }
                ClienteEstado = respuesta.EstadoCliente;
                NifValidado = respuesta.NifValidado;
                if (!NifValidado)
                {
                    DialogService.ShowError("El NIF " + ClienteNif + " no es válido (o no corresponde a " + ClienteNombre + ")");
                }
            }
            catch (Exception ex)
            {
                DialogService.ShowError(ex.Message);
            }
        }
        private async Task GoToDatosContacto()
        {
            try
            {
                ClienteFormaPago = FormaPagoRecibo ? Constantes.FormasPago.RECIBO : FormaPagoTarjeta ? Constantes.FormasPago.TARJETA : Constantes.FormasPago.EFECTIVO;
                ClientePlazosPago = FormaPagoTarjeta ? Constantes.PlazosPago.PREPAGO : Constantes.PlazosPago.CONTADO;
                RespuestaDatosBancoCliente respuesta = await Servicio.ValidarDatosPago(ClienteFormaPago, ClientePlazosPago, ClienteIban);
                ClienteIban = respuesta.IbanFormateado;
                if (!respuesta.DatosPagoValidos || (!respuesta.IbanValido && FormaPagoRecibo))
                {
                    ClienteDatosPagoValidados = false;
                    DialogService.ShowError("Datos de Pago no son válidos");
                    return;
                } else
                {
                    ClienteDatosPagoValidados = true;
                }

            }
            catch (Exception ex)
            {
                DialogService.ShowError(ex.Message);
            }
        }

        public void CrearContacto(string cifNif, string nombre)
        {
            throw new NotImplementedException();
        }

    }
}

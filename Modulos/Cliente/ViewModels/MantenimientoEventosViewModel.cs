using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ControlesUsuario.Services;
using ControlesUsuario.Dialogs;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Modulos.Cliente.Models;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;

namespace Nesto.Modulos.Cliente
{
    /// <summary>
    /// NestoAPI#591: mantenimiento de eventos (cursos, masterclass…) con señal: título, fecha, importe de la señal y si está
    /// activo.
    /// <para>Nesto#517 (NestoAPI#611, decisiones de Carlos del 14/10/26): cada evento es de una tienda (Reina o Alcobendas) y
    /// lo mantiene esa tienda (grupo Tiendas), Administración y Dirección; los que no tienen tienda, Tienda online. Lleva la
    /// referencia del curso, plazas, lugar y descripción. Del evento seleccionado se ven los inscritos: inscribir (sin pedido),
    /// anular, marcar pagada a mano (tarjeta, transferencia o efectivo), pasar lista y relanzar la facturación del curso. Los
    /// permisos finos (qué tienda puede con qué evento) los vuelve a comprobar la API.</para>
    /// </summary>
    public class MantenimientoEventosViewModel : ObservableObject, IReceptorNavegacion
    {
        private readonly IEventosService _servicio;
        private readonly IServicioDialogos _dialogService;
        private readonly IServicioPortapapeles _portapapeles;

        public MantenimientoEventosViewModel(IEventosService servicio, IConfiguracion configuracion, IServicioDialogos dialogService,
            IServicioPortapapeles portapapeles = null)
        {
            _servicio = servicio;
            Configuracion = configuracion;
            _dialogService = dialogService;
            _portapapeles = portapapeles ?? new ServicioPortapapeles();
            Titulo = "Eventos";
            Tiendas = new List<TiendaEvento>
            {
                new(TiendaEvento.REINA, "Reina"),
                new(TiendaEvento.ALCOBENDAS, "Alcobendas")
            };
            // Carlos 22/10/26: el formato es Presencial u Online (webinar); la tienda es obligatoria en los dos.
            Formatos = new List<OpcionEvento>
            {
                new(EventoModel.FORMATO_PRESENCIAL, "Presencial"),
                new(EventoModel.FORMATO_ONLINE, "Online (webinar)"),
                // Nesto#626 (sugerencia 1064 de Reina): presencial y online a la vez; cada inscrito dice cómo viene.
                new(EventoModel.FORMATO_MIXTO, "Mixto (presencial y online)")
            };
            FiltrosFormaAsistencia = new List<OpcionEvento>
            {
                new(FILTRO_FORMA_TODOS, "Todos"),
                new(InscripcionEventoModel.FORMA_PRESENCIAL, "Presencial"),
                new(InscripcionEventoModel.FORMA_ONLINE, "Online"),
                new(FILTRO_FORMA_SIN_INDICAR, "Sin indicar")
            };
            _filtroFormaAsistencia = FiltrosFormaAsistencia[0];
            _formatoEdicion = Formatos[0];
            FormasPago = MarcarPagoInscripcionModel.FORMAS_PAGO.ToList();
            CargarCommand = new AsyncRelayCommand(CargarAsync);
            // Nesto#619: crear, modificar, pagos, lista, imagen y lo que cambia una inscripción, solo quien mantiene eventos
            // (TieneAcceso); la API lo vuelve a comprobar (403 → su mensaje). Inscribir y copiar el enlace, todos.
            NuevoCommand = new RelayCommand(OnNuevo, () => TieneAcceso);
            GuardarCommand = new AsyncRelayCommand(GuardarAsync, () => SePuedeEditar);
            // NestoAPI#843: el importe mínimo solo se edita con productos que comprar
            ProductosRequeridosEdicion.CollectionChanged += (s, e) =>
            {
                OnPropertyChanged(nameof(HayProductosRequeridos));
                AvisarCambioCoste();
            };
            ComprobarProductoCommand = new AsyncRelayCommand(ComprobarProductoAsync, () => !string.IsNullOrWhiteSpace(ProductoCursoEdicion));
            CrearProductoCursoCommand = new AsyncRelayCommand(CrearProductoCursoAsync, () => SePuedeEditar && _idEdicion > 0 && !TieneReferenciaForzada);
            InscribirCommand = new AsyncRelayCommand(InscribirAsync, () => Seleccionado?.Id > 0);
            AnularInscripcionCommand = new AsyncRelayCommand(AnularInscripcionAsync, () => SePuedeAnularSeleccionada);
            CambiarFormaPagoCommand = new AsyncRelayCommand(CambiarFormaPagoAsync, () => SePuedeCambiarFormaPagoSeleccionada);
            ConfirmaAsistenciaCommand = new AsyncRelayCommand(() => ConfirmarAsistenciaAsync(AsistenciaConfirmadaModel.CONFIRMA),
                () => TieneAcceso && InscripcionSeleccionada?.SePuedeConfirmarAsistencia == true);
            NoPodraIrCommand = new AsyncRelayCommand(() => ConfirmarAsistenciaAsync(AsistenciaConfirmadaModel.NO_PODRA_IR),
                () => TieneAcceso && InscripcionSeleccionada?.SePuedeConfirmarAsistencia == true);
            SubirImagenCommand = new AsyncRelayCommand(SubirImagenAsync, () => SePuedeEditar && _idEdicion > 0);
            QuitarImagenCommand = new AsyncRelayCommand(QuitarImagenAsync, () => SePuedeEditar && _idEdicion > 0 && !string.IsNullOrWhiteSpace(ImagenUrl));
            // Sugerencia 1332: el dosier, quien mantiene el evento (como guardarlo)
            SubirDosierCommand = new AsyncRelayCommand(SubirDosierAsync, () => SePuedeEditar && _idEdicion > 0);
            AbrirDosierCommand = new AsyncRelayCommand(AbrirDosierAsync, () => SePuedeEditar && _idEdicion > 0 && Dosier != null);
            QuitarDosierCommand = new AsyncRelayCommand(QuitarDosierAsync, () => SePuedeEditar && _idEdicion > 0 && Dosier != null);
            // Carlos (19/11/26): «Marcar pagada» es la salida de emergencia de Administración; las tiendas cobran la señal en Cajas
            MarcarPagadaCommand = new AsyncRelayCommand(MarcarPagadaAsync, () => VeMarcarPagada && InscripcionSeleccionada?.SePuedeMarcarPagada == true);
            FacturarCommand = new AsyncRelayCommand(FacturarAsync, () => TieneAcceso && InscripcionSeleccionada?.SePuedeFacturar == true);
            GuardarAsistenciaCommand = new AsyncRelayCommand(GuardarAsistenciaAsync, () => SePuedePasarLista);
            RecargarInscripcionesCommand = new AsyncRelayCommand(CargarInscripcionesAsync, () => Seleccionado?.Id > 0);
            // Sugerencia 1362 (Pilar): la hoja para pasar lista el día de la formación (todos los que ven los inscritos)
            ImprimirListaCommand = new RelayCommand(ImprimirLista, () => Seleccionado?.Id > 0 && ListaAsistenciaImprimible.Filas(Inscripciones).Any());
            AnunciarOtraVezCommand = new AsyncRelayCommand(AnunciarOtraVezAsync, () => PuedeAnunciarOtraVez);
            CopiarEnlaceCommand = new RelayCommand<InscripcionEventoModel>(CopiarEnlace,
                i => (i ?? InscripcionSeleccionada)?.TieneEnlacePago == true);
            CopiarDatosTransferenciaCommand = new AsyncRelayCommand<InscripcionEventoModel>(CopiarDatosTransferenciaAsync,
                i => (i ?? InscripcionSeleccionada)?.SePuedenCopiarDatosTransferencia == true);
            CambiarAsistentesCommand = new AsyncRelayCommand<InscripcionEventoModel>(i => CambiarAsistentesAsync(i ?? InscripcionSeleccionada),
                i => TieneAcceso && (i ?? InscripcionSeleccionada)?.SePuedenCambiarAsistentes == true);
            PasarCursoACuponCommand = new AsyncRelayCommand(PasarCursoACuponAsync, () => VePasarCursoACupon);
        }

        // ---------------- Carlos 02/12/26 (NestoAPI): pasar el curso a cupón con IVA ----------------

        public const string TITULO_CURSO_A_CUPON = "Pasar el curso a cupón con IVA";

        /// <summary>El botón solo se ve si la API lo permite para la inscripción seleccionada (con la API de antes, nunca).</summary>
        public bool VePasarCursoACupon => InscripcionSeleccionada?.PuedePasarCursoACupon == true;

        public AsyncRelayCommand PasarCursoACuponCommand { get; }

        /// <summary>
        /// Llama con ensayo=true y enseña lo que haría (diálogo con «Cancelar» por defecto). Solo con «Hacer las dos facturas» llama de
        /// verdad; después dice los números de las dos facturas y recarga la lista (la fila pasa a enseñarlos). Los errores de la API, tal cual.
        /// </summary>
        public async Task PasarCursoACuponAsync()
        {
            InscripcionEventoModel inscripcion = InscripcionSeleccionada;
            if (inscripcion == null || !inscripcion.PuedePasarCursoACupon)
            {
                return;
            }
            ResultadoCursoACuponModel ensayo;
            try
            {
                EstaOcupado = true;
                ensayo = await _servicio.PasarCursoACupon(inscripcion.Id, ensayo: true);
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
                return;
            }
            finally
            {
                EstaOcupado = false;
            }
            if (ensayo == null)
            {
                _dialogService.ShowError("La API no ha dicho qué haría al pasar el curso a cupón con IVA. No se ha hecho nada.");
                return;
            }
            if (ensayo.YaHecho)
            {
                _dialogService.ShowNotification(TITULO_CURSO_A_CUPON, $"Este curso ya estaba pasado a cupón con IVA. {ensayo.TextoFacturasCreadas}".Trim());
                await CargarInscripcionesAsync();
                return;
            }

            ResultadoDialogo respuesta;
            try
            {
                respuesta = await _dialogService.ShowDialogAsync(CursoACuponDialogViewModel.NOMBRE, new ParametrosDialogo
                {
                    { CursoACuponDialogViewModel.PARAMETRO_ENSAYO, ensayo }
                });
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
                return;
            }
            if (respuesta?.Result != ResultadoBoton.OK)
            {
                return;
            }

            ResultadoCursoACuponModel hecho;
            try
            {
                EstaOcupado = true;
                hecho = await _servicio.PasarCursoACupon(inscripcion.Id, ensayo: false);
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
                await CargarInscripcionesAsync(); // por si se quedó a medias: la fila dice cómo está
                return;
            }
            finally
            {
                EstaOcupado = false;
            }
            await CargarInscripcionesAsync();
            _dialogService.ShowNotification(TITULO_CURSO_A_CUPON, TextoCursoACuponHecho(hecho));
        }

        /// <summary>PURA. Lo que se dice al terminar: los dos números, cómo queda el extracto y los avisos que añada la API.</summary>
        public static string TextoCursoACuponHecho(ResultadoCursoACuponModel hecho)
        {
            if (hecho == null)
            {
                return "Se ha pasado el curso a cupón con IVA.";
            }
            List<string> partes = new() { hecho.TextoFacturasCreadas ?? "Se ha pasado el curso a cupón con IVA." };
            if (!string.IsNullOrWhiteSpace(hecho.Extracto?.Texto))
            {
                partes.Add(hecho.Extracto.Texto.Trim());
            }
            if (!string.IsNullOrWhiteSpace(hecho.Mensaje))
            {
                partes.Add(hecho.Mensaje.Trim());
            }
            return string.Join(Environment.NewLine, partes);
        }

        /// <summary>
        /// Nesto#619: anular una inscripción sin pagar, quien mantiene eventos o el comercial de ese cliente (la inscribe él);
        /// la API deja anular a cualquiera de la casa.
        /// </summary>
        public bool SePuedeAnularSeleccionada => InscripcionSeleccionada?.SePuedeAnular == true
            && (TieneAcceso || InscripcionSeleccionada.EsDeMisClientes == true);

        // ---------------- Carlos 29/10/26: copiar el enlace de pago de un inscrito para reenviarlo ----------------

        /// <summary>Con la fila del botón, o la seleccionada (menú contextual).</summary>
        public RelayCommand<InscripcionEventoModel> CopiarEnlaceCommand { get; }

        private string _avisoEnlace;
        /// <summary>«Enlace de … copiado: péguelo en WhatsApp o donde quiera.» (se ve junto a los inscritos).</summary>
        public string AvisoEnlace { get => _avisoEnlace; private set => SetProperty(ref _avisoEnlace, value); }

        public void CopiarEnlace(InscripcionEventoModel inscripcion)
        {
            inscripcion ??= InscripcionSeleccionada;
            if (inscripcion?.TieneEnlacePago != true)
            {
                return;
            }
            if (_portapapeles.Copiar(inscripcion.UrlPago.Trim()))
            {
                AvisoEnlace = inscripcion.TextoEnlaceCopiado;
            }
            else
            {
                AvisoEnlace = null;
                _dialogService.ShowError(InscripcionEventoModel.ERROR_COPIAR_ENLACE);
            }
        }

        // ---------------- Nesto#649 (NestoAPI#887): los datos para pagar la señal por transferencia ----------------

        /// <summary>Con la fila, o la seleccionada (botón y menú contextual). Solo inscripciones reservadas de pago.</summary>
        public AsyncRelayCommand<InscripcionEventoModel> CopiarDatosTransferenciaCommand { get; }

        /// <summary>
        /// Pide a la API los datos de la transferencia (IBAN, beneficiario, concepto e importe de la señal) y copia su texto, listo
        /// para pegar en WhatsApp o en el correo. Lo que se copia lo decide la API. Devuelve lo copiado (null si no).
        /// </summary>
        public async Task<string> CopiarDatosTransferenciaAsync(InscripcionEventoModel inscripcion)
        {
            inscripcion ??= InscripcionSeleccionada;
            if (inscripcion?.SePuedenCopiarDatosTransferencia != true)
            {
                return null;
            }
            AvisoEnlace = null;
            DatosTransferenciaInscripcionModel datos;
            try
            {
                datos = await _servicio.LeerDatosTransferencia(inscripcion.Id);
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
                return null;
            }
            if (datos == null)
            {
                _dialogService.ShowError(DatosTransferenciaInscripcionModel.API_SIN_DATOS);
                return null;
            }
            string texto = DatosTransferenciaInscripcionModel.TextoParaCopiar(datos);
            if (string.IsNullOrWhiteSpace(texto))
            {
                _dialogService.ShowError(DatosTransferenciaInscripcionModel.SIN_DATOS);
                return null;
            }
            if (!_portapapeles.Copiar(texto))
            {
                _dialogService.ShowError(DatosTransferenciaInscripcionModel.ERROR_COPIAR);
                return null;
            }
            // NestoAPI#887: el Recordatorio es para quien copia (quién apunta el cobro): se enseña, no se copia
            AvisoEnlace = DatosTransferenciaInscripcionModel.TextoCopiados(inscripcion.Nombre, datos.Recordatorio);
            return texto;
        }

        public IConfiguracion Configuracion { get; }

        public string Titulo { get; }

        /// <summary>
        /// Quién ve el mantenimiento: Tienda online (eventos sin tienda), las tiendas, Administración, Dirección e Informática.
        /// Qué evento puede tocar cada uno lo decide la API (403 con el motivo).
        /// </summary>
        public static bool PuedeMantener(IConfiguracion configuracion) =>
            configuracion != null && (configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.TIENDA_ON_LINE)
                || configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.TIENDAS)
                || configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ADMINISTRACION)
                || configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION)
                || configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.INFORMATICA));

        /// <summary>
        /// Nesto#619 (sugerencia 1021 de Sancho, Carlos 04/11/26): la pantalla de eventos la ve cualquier usuario de Nesto: la
        /// lista de eventos y la de inscritos son de consulta para todos e «Inscribir» también (la API acota a quién: cada
        /// comercial a sus clientes, NestoAPI#741). Lo demás (crear y modificar eventos, pagos, lista, imagen…), quien
        /// <see cref="PuedeMantener"/>.
        /// </summary>
        public static bool PuedeVer(IConfiguracion configuracion) => configuracion != null;

        /// <summary>Puede crear y modificar eventos, marcar pagos, pasar lista… (si no, la pantalla es de consulta).</summary>
        public bool TieneAcceso => PuedeMantener(Configuracion);

        /// <summary>
        /// NestoAPI#875 (Carlos 17/11/26, «con un grupo»): quién ve y cambia el enlace de la conexión online: Tiendas, Administración,
        /// Dirección e Informática. Gemela de PermisosEventos.PuedeVerEnlaceOnline de la API (que es la que manda: a los demás ni se
        /// lo devuelve ni se lo acepta).
        /// </summary>
        public static bool PuedeVerEnlaceOnline(IConfiguracion configuracion) =>
            configuracion != null && (configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.TIENDAS)
                || configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ADMINISTRACION)
                || configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION)
                || configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.INFORMATICA));

        /// <summary>
        /// Carlos (19/11/26): «Marcar pagada» a mano (sin contabilizar nada) queda solo para Administración, Dirección e Informática.
        /// Las tiendas cobran la señal en Cajas (pestaña Cobros), que apunta el cobro, factura el curso y emite el cupón. Gemela de
        /// PermisosEventos.PuedeMarcarPagadaAMano de la API (que es la que manda: a los demás les contesta 403).
        /// </summary>
        public static bool PuedeMarcarPagadaAMano(IConfiguracion configuracion) =>
            configuracion != null && (configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ADMINISTRACION)
                || configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION)
                || configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.INFORMATICA));

        /// <summary>El recuadro «Marcar pagada» solo se pinta a quien puede usarlo.</summary>
        public bool VeMarcarPagada => PuedeMarcarPagadaAMano(Configuracion);

        /// <summary>NestoAPI#875: el campo «Enlace de la conexión online» solo se pinta a quien puede verlo.</summary>
        public bool VeEnlaceOnline => PuedeVerEnlaceOnline(Configuracion);

        private string _enlaceOnlineEdicion;
        /// <summary>NestoAPI#875: el enlace de la conexión online del evento (vacío: vale la dirección web de «Lugar»).</summary>
        public string EnlaceOnlineEdicion { get => _enlaceOnlineEdicion; set => SetProperty(ref _enlaceOnlineEdicion, value); }

        public const string ERROR_ENLACE_ONLINE = "El enlace de la conexión online tiene que ser una dirección web completa, como https://teams.microsoft.com/…";

        /// <summary>NestoAPI#875: vacío o una dirección web (http/https) sin espacios. La API lo vuelve a comprobar.</summary>
        public static bool EnlaceOnlineValido(string enlace)
        {
            string limpio = enlace?.Trim();
            if (string.IsNullOrEmpty(limpio))
            {
                return true;
            }
            return !limpio.Any(char.IsWhiteSpace) && limpio.Length <= 500
                && Uri.TryCreate(limpio, UriKind.Absolute, out Uri uri)
                && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);
        }

        /// <summary>
        /// NestoAPI#875: lo que se manda: a quien no puede verlo, nada (null: no se toca); a quien puede, lo escrito o "" para
        /// quitarlo.
        /// </summary>
        public string EnlaceOnlineParaGuardar() => VeEnlaceOnline ? (Limpiar(EnlaceOnlineEdicion) ?? string.Empty) : null;

        /// <summary>Nesto#619: sin permisos de mantenimiento, la pantalla es de consulta (con el aviso de qué puede hacer).</summary>
        public bool SoloConsulta => !TieneAcceso;

        public const string AVISO_SOLO_CONSULTA =
            "Puede consultar los eventos y sus inscritos, e inscribir a sus clientes. Crear o modificar eventos, marcar pagos y " +
            "pasar lista lo hacen las tiendas, Administración y Dirección.";

        public const string SIN_PERMISO_MANTENER =
            "No tiene permiso para modificar eventos: los mantiene cada tienda (los de Reina, Reina; los de Alcobendas, Alcobendas), Administración y Dirección.";

        public const string SIN_PERMISO_INSCRIPCION =
            "No tiene permiso para cambiar esta inscripción: lo hacen la tienda del evento, Administración y Dirección.";

        /// <summary>La ficha del evento se puede tocar: hay uno elegido (o nuevo) y quien mira lo mantiene.</summary>
        public bool SePuedeEditar => Editando && TieneAcceso;

        // ---------------- Nesto#619: «Solo mis clientes» en los inscritos ----------------

        private bool _soloMisClientes;
        private bool _soloMisClientesDecidido;
        /// <summary>
        /// Solo los inscritos que son clientes del usuario (su vendedor o, si es jefe de equipo, de su equipo; lo calcula la
        /// API en EsDeMisClientes). Por defecto, marcado para los comerciales sin permisos de mantenimiento y desmarcado para
        /// las tiendas, Administración, Dirección… (y para quien no es comercial).
        /// </summary>
        public bool SoloMisClientes
        {
            get => _soloMisClientes;
            set
            {
                _soloMisClientesDecidido = true;
                if (SetProperty(ref _soloMisClientes, value))
                {
                    AplicarFiltroInscripciones();
                }
            }
        }

        /// <summary>La API dice de quién es cada inscrito (con una API anterior a Nesto#619 no: el filtro no se enseña).</summary>
        public bool HayFiltroMisClientes => Inscripciones?.Any(i => i.EsDeMisClientes.HasValue) == true;

        private ObservableCollection<InscripcionEventoModel> _inscripcionesVisibles = new();
        /// <summary>Las tarjetas que se ven: todas o, con <see cref="SoloMisClientes"/>, las de sus clientes.</summary>
        public ObservableCollection<InscripcionEventoModel> InscripcionesVisibles
        {
            get => _inscripcionesVisibles;
            private set => SetProperty(ref _inscripcionesVisibles, value);
        }

        private bool FiltroMisClientesActivo => SoloMisClientes && HayFiltroMisClientes;

        /// <summary>«Ninguno de sus clientes está inscrito en este evento.» cuando el filtro deja la lista vacía.</summary>
        public string AvisoFiltroMisClientes => FiltroMisClientesActivo && !InscripcionesVisibles.Any() && Inscripciones.Any()
            ? "Ninguno de sus clientes está inscrito en este evento. Quite «Solo mis clientes» para ver a todos."
            : string.Empty;

        public static IEnumerable<InscripcionEventoModel> FiltrarMisClientes(IEnumerable<InscripcionEventoModel> lista, bool soloMisClientes) =>
            (lista ?? Enumerable.Empty<InscripcionEventoModel>()).Where(i => !soloMisClientes || i.EsDeMisClientes != false);

        // ---------------- Sugerencia 1141 (Paloma): «Ver anuladas» en los inscritos ----------------

        private bool _verAnuladas;
        private bool _verAnuladasDecidido;
        /// <summary>
        /// Con él desmarcado (por defecto) las inscripciones anuladas no salen en la lista; las caducadas sí, porque todavía se
        /// pueden pagar tarde, marcar pagadas o reenviar el enlace. No cambia los contadores de la cabecera (ya no cuentan las
        /// anuladas). Se recuerda por usuario (parámetro <see cref="Parametros.Claves.EventosVerAnuladas"/>).
        /// </summary>
        public bool VerAnuladas
        {
            get => _verAnuladas;
            set
            {
                _verAnuladasDecidido = true;
                if (SetProperty(ref _verAnuladas, value))
                {
                    AplicarFiltroInscripciones();
                    _ = GuardarVerAnuladasAsync(value);
                }
            }
        }

        public static IEnumerable<InscripcionEventoModel> FiltrarAnuladas(IEnumerable<InscripcionEventoModel> lista, bool verAnuladas) =>
            (lista ?? Enumerable.Empty<InscripcionEventoModel>()).Where(i => verAnuladas || i.Estado != InscripcionEventoModel.ANULADA);

        private async Task LeerVerAnuladasAsync()
        {
            if (_verAnuladasDecidido || Configuracion == null)
            {
                return;
            }
            _verAnuladasDecidido = true;
            bool valor;
            try
            {
                valor = (await Configuracion.leerParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.EventosVerAnuladas))?.Trim() == "1";
            }
            catch
            {
                valor = false; // es una comodidad: sin parámetro, no se ven
            }
            if (SetProperty(ref _verAnuladas, valor, nameof(VerAnuladas)))
            {
                AplicarFiltroInscripciones();
            }
        }

        private async Task GuardarVerAnuladasAsync(bool valor)
        {
            if (Configuracion == null)
            {
                return;
            }
            try
            {
                await Configuracion.GuardarParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.EventosVerAnuladas, valor ? "1" : "0");
            }
            catch
            {
                // Es una comodidad: si no se puede guardar, la próxima vez sale como estaba
            }
        }

        // ---------------- Nesto#626 (NestoAPI#829, sugerencia 1064 de Reina): presencial u online en los eventos mixtos ----------------

        public const string FILTRO_FORMA_TODOS = "";
        public const string FILTRO_FORMA_SIN_INDICAR = "-";

        /// <summary>El evento seleccionado es mixto: solo entonces se ven el combo de cada tarjeta, el filtro, el orden y el contador.</summary>
        public bool EventoEsMixto => Seleccionado?.EsMixto == true;

        /// <summary>Lo que se puede elegir en el combo de cada tarjeta.</summary>
        public IReadOnlyList<OpcionEvento> OpcionesFormaAsistencia => InscripcionEventoModel.OPCIONES_FORMA_ASISTENCIA;

        /// <summary>Todos / Presencial / Online / Sin indicar.</summary>
        public List<OpcionEvento> FiltrosFormaAsistencia { get; }

        private OpcionEvento _filtroFormaAsistencia;
        public OpcionEvento FiltroFormaAsistencia
        {
            get => _filtroFormaAsistencia;
            set
            {
                if (SetProperty(ref _filtroFormaAsistencia, value ?? FiltrosFormaAsistencia[0]))
                {
                    AplicarFiltroInscripciones();
                }
            }
        }

        private bool _ordenarPorFormaAsistencia;
        /// <summary>Primero las presenciales, luego las online y al final las sin indicar (dentro de cada grupo, como venían).</summary>
        public bool OrdenarPorFormaAsistencia
        {
            get => _ordenarPorFormaAsistencia;
            set
            {
                if (SetProperty(ref _ordenarPorFormaAsistencia, value))
                {
                    AplicarFiltroInscripciones();
                }
            }
        }

        /// <summary>
        /// «5 presencial · 3 online · 1 sin indicar» en PERSONAS (NestoAPI#832, para preparar la sala y las conexiones): cada
        /// inscripción viva suma sus asistentes (NestoAPI#811; vacío o 0 = 1) en su forma de asistencia. Las anuladas y caducadas
        /// no cuentan. Vacío si no es mixto.
        /// </summary>
        public string ResumenFormaAsistencia
        {
            get
            {
                if (!EventoEsMixto)
                {
                    return string.Empty;
                }
                List<InscripcionEventoModel> vivas = (Inscripciones ?? Enumerable.Empty<InscripcionEventoModel>())
                    .Where(i => i.Estado != InscripcionEventoModel.CADUCADA && i.Estado != InscripcionEventoModel.ANULADA).ToList();
                int presencial = vivas.Where(i => i.FormaAsistenciaGuardada == InscripcionEventoModel.FORMA_PRESENCIAL).Sum(i => i.NumeroAsistentes);
                int online = vivas.Where(i => i.FormaAsistenciaGuardada == InscripcionEventoModel.FORMA_ONLINE).Sum(i => i.NumeroAsistentes);
                int sinIndicar = vivas.Sum(i => i.NumeroAsistentes) - presencial - online;
                string texto = $"{presencial} presencial · {online} online";
                return sinIndicar > 0 ? $"{texto} · {sinIndicar} sin indicar" : texto;
            }
        }

        /// <summary>El filtro de la cabecera: <see cref="FILTRO_FORMA_TODOS"/>, Presencial, Online o <see cref="FILTRO_FORMA_SIN_INDICAR"/>.</summary>
        public static IEnumerable<InscripcionEventoModel> FiltrarFormaAsistencia(IEnumerable<InscripcionEventoModel> lista, string filtro)
        {
            IEnumerable<InscripcionEventoModel> todas = lista ?? Enumerable.Empty<InscripcionEventoModel>();
            if (string.IsNullOrEmpty(filtro))
            {
                return todas;
            }
            string buscado = filtro == FILTRO_FORMA_SIN_INDICAR ? string.Empty : filtro;
            return todas.Where(i => i.FormaAsistenciaGuardada == buscado);
        }

        /// <summary>Presencial, Online, sin indicar; estable (dentro de cada grupo, el orden de la API).</summary>
        public static IEnumerable<InscripcionEventoModel> OrdenarFormaAsistencia(IEnumerable<InscripcionEventoModel> lista) =>
            (lista ?? Enumerable.Empty<InscripcionEventoModel>()).OrderBy(i =>
                i.FormaAsistenciaGuardada == InscripcionEventoModel.FORMA_PRESENCIAL ? 0
                : i.FormaAsistenciaGuardada == InscripcionEventoModel.FORMA_ONLINE ? 1
                : 2);

        private bool _poniendoFormaAsistencia;

        /// <summary>
        /// Guarda lo elegido en el combo de la tarjeta (PUT api/Eventos/Inscripciones/{id}/FormaAsistencia). Si la API no lo
        /// acepta, enseña su mensaje y el combo vuelve a lo que había. Al guardarse, el filtro, el orden y el contador se rehacen.
        /// </summary>
        public async Task CambiarFormaAsistenciaAsync(InscripcionEventoModel inscripcion)
        {
            if (inscripcion == null)
            {
                return;
            }
            string nueva = inscripcion.FormaAsistenciaEdicion ?? string.Empty;
            string actual = inscripcion.FormaAsistenciaGuardada;
            if (nueva == actual)
            {
                return;
            }
            if (!TieneAcceso)
            {
                _dialogService.ShowError(SIN_PERMISO_INSCRIPCION);
                VolverAFormaGuardada(inscripcion, actual);
                return;
            }
            try
            {
                EstaOcupado = true;
                InscripcionEventoModel guardada = await _servicio.CambiarFormaAsistencia(inscripcion.Id, nueva);
                VolverAFormaGuardada(inscripcion, guardada != null ? guardada.FormaAsistencia : nueva);
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
                VolverAFormaGuardada(inscripcion, actual);
            }
            finally
            {
                EstaOcupado = false;
            }
            AplicarFiltroInscripciones();
        }

        private void VolverAFormaGuardada(InscripcionEventoModel inscripcion, string forma)
        {
            _poniendoFormaAsistencia = true;
            try
            {
                inscripcion.PonerFormaAsistencia(forma);
            }
            finally
            {
                _poniendoFormaAsistencia = false;
            }
        }

        private void AplicarFiltroInscripciones()
        {
            IEnumerable<InscripcionEventoModel> visibles = FiltrarAnuladas(FiltrarMisClientes(Inscripciones, FiltroMisClientesActivo), VerAnuladas);
            if (EventoEsMixto)
            {
                visibles = FiltrarFormaAsistencia(visibles, FiltroFormaAsistencia?.Valor);
                if (OrdenarPorFormaAsistencia)
                {
                    visibles = OrdenarFormaAsistencia(visibles);
                }
            }
            InscripcionesVisibles = new ObservableCollection<InscripcionEventoModel>(visibles);
            OnPropertyChanged(nameof(ResumenFormaAsistencia));
            if (InscripcionSeleccionada != null && !InscripcionesVisibles.Contains(InscripcionSeleccionada))
            {
                InscripcionSeleccionada = null;
            }
            OnPropertyChanged(nameof(HayFiltroMisClientes));
            OnPropertyChanged(nameof(AvisoFiltroMisClientes));
            OnPropertyChanged(nameof(SePuedePasarLista));
            OnPropertyChanged(nameof(SeOfreceListaAsistencia));
            OnPropertyChanged(nameof(VeCasillaAsistencia));
            OnPropertyChanged(nameof(AvisoListaAsistencia));
            GuardarAsistenciaCommand?.NotifyCanExecuteChanged();
        }

        /// <summary>
        /// El valor inicial de «Solo mis clientes»: marcado si el usuario es comercial (tiene vendedor en sus parámetros) y no
        /// mantiene eventos. Si ya lo ha tocado, no se cambia.
        /// </summary>
        public static bool SoloMisClientesPorDefecto(bool mantieneEventos, string vendedorUsuario) =>
            !mantieneEventos && !string.IsNullOrWhiteSpace(vendedorUsuario);

        private string _vendedorUsuario;

        public void AlLlegar(ParametrosNavegacion parametros)
        {
            if (!Eventos.Any())
            {
                _ = CargarAsync();
            }
        }

        /// <summary>El AlmacénPedidoVta del usuario: si es REI o ALC, los eventos nuevos nacen en su tienda.</summary>
        private string _almacenUsuario;

        public List<TiendaEvento> Tiendas { get; }
        public List<OpcionEvento> Formatos { get; }

        private OpcionEvento _formatoEdicion;
        /// <summary>Presencial (por defecto) u Online (webinar).</summary>
        public OpcionEvento FormatoEdicion { get => _formatoEdicion; set => SetProperty(ref _formatoEdicion, value); }

        private OpcionEvento FormatoPorValor(string valor) =>
            Formatos.FirstOrDefault(f => string.Equals(f.Valor, valor?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? Formatos[0];
        public List<string> FormasPago { get; }

        /// <summary>Todos los eventos leídos (de las dos pestañas).</summary>
        private ObservableCollection<EventoModel> _eventos = new();
        public ObservableCollection<EventoModel> Eventos
        {
            get => _eventos;
            private set
            {
                if (SetProperty(ref _eventos, value ?? new ObservableCollection<EventoModel>()))
                {
                    ActualizarEventosVisibles();
                }
            }
        }

        // ---------------- Pestañas «En curso» y «Pasados» (sugerencia 1617) ----------------

        private int _pestanaSeleccionada = ReglasPestanasEventos.PESTANA_EN_CURSO;
        /// <summary>0 = «En curso» (por defecto), 1 = «Pasados». Ver ReglasPestanasEventos.</summary>
        public int PestanaSeleccionada
        {
            get => _pestanaSeleccionada;
            set
            {
                int pestana = value == ReglasPestanasEventos.PESTANA_PASADOS ? ReglasPestanasEventos.PESTANA_PASADOS : ReglasPestanasEventos.PESTANA_EN_CURSO;
                if (SetProperty(ref _pestanaSeleccionada, pestana))
                {
                    ActualizarEventosVisibles();
                    // El seleccionado que no está en la pestaña nueva deja de estarlo (la lista no puede enseñarlo).
                    if (Seleccionado != null && !EventosVisibles.Contains(Seleccionado))
                    {
                        Seleccionado = null;
                    }
                }
            }
        }

        private ObservableCollection<EventoModel> _eventosVisibles = new();
        /// <summary>Los eventos de la pestaña elegida, en su orden.</summary>
        public ObservableCollection<EventoModel> EventosVisibles
        {
            get => _eventosVisibles;
            private set => SetProperty(ref _eventosVisibles, value);
        }

        public string TextoPestanaEnCurso => ReglasPestanasEventos.TextoPestana("En curso",
            ReglasPestanasEventos.EnCurso(Eventos, Ahora()).Count);

        public string TextoPestanaPasados => ReglasPestanasEventos.TextoPestana("Pasados",
            ReglasPestanasEventos.Pasados(Eventos, Ahora()).Count);

        private void ActualizarEventosVisibles()
        {
            EventosVisibles = new ObservableCollection<EventoModel>(ReglasPestanasEventos.DePestana(Eventos, PestanaSeleccionada, Ahora()));
            OnPropertyChanged(nameof(TextoPestanaEnCurso));
            OnPropertyChanged(nameof(TextoPestanaPasados));
        }

        private EventoModel _seleccionado;
        public EventoModel Seleccionado
        {
            get => _seleccionado;
            set
            {
                // Un evento elegido desde el código (al recargar o al guardar, p. ej. uno nuevo o con la fecha cambiada) que es
                // de la otra pestaña: se pasa a esa pestaña antes, para que la lista lo pueda enseñar seleccionado.
                if (value != null && !ReferenceEquals(value, _seleccionado) && !EventosVisibles.Contains(value) && Eventos.Contains(value))
                {
                    _pestanaSeleccionada = ReglasPestanasEventos.Pestana(value, Ahora());
                    OnPropertyChanged(nameof(PestanaSeleccionada));
                    ActualizarEventosVisibles();
                }
                if (SetProperty(ref _seleccionado, value))
                {
                    InscribirCommand.NotifyCanExecuteChanged();
                    RecargarInscripcionesCommand.NotifyCanExecuteChanged();
                    OnPropertyChanged(nameof(SePuedePasarLista));
                    OnPropertyChanged(nameof(SeOfreceListaAsistencia));
                    OnPropertyChanged(nameof(VeCasillaAsistencia));
                    OnPropertyChanged(nameof(AvisoListaAsistencia));
                    OnPropertyChanged(nameof(EventoEsMixto));
                    OnPropertyChanged(nameof(ResumenFormaAsistencia));
                    GuardarAsistenciaCommand.NotifyCanExecuteChanged();
                    if (value != null)
                    {
                        CargarEdicion(value);
                        _ = CargarInscripcionesAsync();
                    }
                    else
                    {
                        Inscripciones = new ObservableCollection<InscripcionEventoModel>();
                    }
                }
            }
        }

        // ---------------- Edición del evento ----------------
        // Una copia del seleccionado (o un evento nuevo); la fila no se toca hasta guardar con éxito.
        private int _idEdicion;

        private bool _editando;
        public bool Editando
        {
            get => _editando;
            private set
            {
                if (SetProperty(ref _editando, value))
                {
                    OnPropertyChanged(nameof(SePuedeEditar));
                    GuardarCommand.NotifyCanExecuteChanged();
                    SubirImagenCommand?.NotifyCanExecuteChanged();
                    CrearProductoCursoCommand?.NotifyCanExecuteChanged();
                    QuitarImagenCommand?.NotifyCanExecuteChanged();
                    NotificarComandosDosier();
                }
            }
        }

        private void NotificarComandosDosier()
        {
            SubirDosierCommand?.NotifyCanExecuteChanged();
            AbrirDosierCommand?.NotifyCanExecuteChanged();
            QuitarDosierCommand?.NotifyCanExecuteChanged();
        }

        public bool EsNuevo => Editando && _idEdicion == 0;

        private string _tituloEdicion;
        public string TituloEdicion { get => _tituloEdicion; set => SetProperty(ref _tituloEdicion, value); }

        private DateTime? _fechaEdicion;
        public DateTime? FechaEdicion { get => _fechaEdicion; set => SetProperty(ref _fechaEdicion, value); }

        private decimal _importeSenalEdicion;
        public decimal ImporteSenalEdicion
        {
            get => _importeSenalEdicion;
            set
            {
                if (SetProperty(ref _importeSenalEdicion, value))
                {
                    AvisarCambioCoste();
                }
            }
        }

        private bool _activoEdicion = true;
        public bool ActivoEdicion { get => _activoEdicion; set => SetProperty(ref _activoEdicion, value); }

        private TiendaEvento _tiendaEdicion;
        public TiendaEvento TiendaEdicion { get => _tiendaEdicion; set => SetProperty(ref _tiendaEdicion, value); }

        private string _productoCursoEdicion;
        public string ProductoCursoEdicion
        {
            get => _productoCursoEdicion;
            set
            {
                if (SetProperty(ref _productoCursoEdicion, value))
                {
                    NombreProductoCurso = null;
                    ComprobarProductoCommand.NotifyCanExecuteChanged();
                    CrearProductoCursoCommand?.NotifyCanExecuteChanged();
                    OnPropertyChanged(nameof(TieneReferenciaForzada));
                }
            }
        }

        /// <summary>«EVENTO00007»: la referencia propia del evento (reembolsable); con «NR», la no reembolsable.</summary>
        public static string ReferenciaPropia(int idEvento) => $"EVENTO{idEvento:D5}";

        /// <summary>
        /// Hay escrita una referencia de curso que no es la propia del evento (p. ej. 90077, que pueden compartir varios
        /// eventos): esa sirve para todas las modalidades, así que «Crear referencia» no hace falta (ni crea la NR).
        /// </summary>
        public bool TieneReferenciaForzada
        {
            get
            {
                string referencia = Limpiar(ProductoCursoEdicion);
                if (referencia == null)
                {
                    return false;
                }
                string propia = ReferenciaPropia(_idEdicion);
                return _idEdicion <= 0
                    || (!string.Equals(referencia, propia, StringComparison.OrdinalIgnoreCase)
                        && !string.Equals(referencia, propia + "NR", StringComparison.OrdinalIgnoreCase));
            }
        }

        private string _nombreProductoCurso;
        /// <summary>Lo que se enseña al comprobar la referencia: nombre e IVA, o que no existe.</summary>
        public string NombreProductoCurso { get => _nombreProductoCurso; private set => SetProperty(ref _nombreProductoCurso, value); }

        private int? _plazasEdicion;
        /// <summary>Vacío = sin límite.</summary>
        public int? PlazasEdicion { get => _plazasEdicion; set => SetProperty(ref _plazasEdicion, value); }

        private string _lugarEdicion;
        public string LugarEdicion { get => _lugarEdicion; set => SetProperty(ref _lugarEdicion, value); }

        private string _descripcionLargaEdicion;
        public string DescripcionLargaEdicion { get => _descripcionLargaEdicion; set => SetProperty(ref _descripcionLargaEdicion, value); }

        // NestoAPI#690 (corte 1b, contrato provisional): horario, ponente, imagen y la señal no reembolsable.

        /// <summary>NestoAPI#690: por defecto, la reembolsable (con cupón) es de 100 € y la no reembolsable de 60 €.</summary>
        public const decimal SENAL_REEMBOLSABLE_DEFECTO = 100;
        public const decimal SENAL_NO_REEMBOLSABLE_DEFECTO = 60;

        private string _horaInicioEdicion;
        /// <summary>«10:00» (vacío = sin hora).</summary>
        public string HoraInicioEdicion { get => _horaInicioEdicion; set => SetProperty(ref _horaInicioEdicion, value); }

        private string _horaFinEdicion;
        public string HoraFinEdicion { get => _horaFinEdicion; set => SetProperty(ref _horaFinEdicion, value); }

        private string _ponenteEdicion;
        public string PonenteEdicion { get => _ponenteEdicion; set => SetProperty(ref _ponenteEdicion, value); }

        private decimal? _importeSenalNoReembolsableEdicion;
        /// <summary>Sin cupón. Las dos señales a 0: evento gratuito.</summary>
        public decimal? ImporteSenalNoReembolsableEdicion
        {
            get => _importeSenalNoReembolsableEdicion;
            set
            {
                if (SetProperty(ref _importeSenalNoReembolsableEdicion, value))
                {
                    AvisarCambioCoste();
                }
            }
        }

        private decimal _pedidoMinimoCuponEdicion;
        /// <summary>
        /// NestoAPI#613: el pedido mínimo (IVA incluido, solo productos) para usar el cupón de la señal reembolsable. 0 = cualquier
        /// importe (por defecto y con la API de antes).
        /// </summary>
        public decimal PedidoMinimoCuponEdicion
        {
            get => _pedidoMinimoCuponEdicion;
            set => SetProperty(ref _pedidoMinimoCuponEdicion, value);
        }

        private string _imagenUrl;
        /// <summary>NestoAPI#690: la imagen del evento seleccionado (solo se enseña; la subida está pendiente del contrato).</summary>
        public string ImagenUrl
        {
            get => _imagenUrl;
            private set
            {
                if (SetProperty(ref _imagenUrl, value))
                {
                    QuitarImagenCommand?.NotifyCanExecuteChanged();
                }
            }
        }

        /// <summary>Elige el fichero de la imagen (null = cancelado). Sustituible en los tests.</summary>
        public Func<string> ElegirImagen { get; set; } = ElegirImagenWpf;

        private static string ElegirImagenWpf()
        {
            var dialogo = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Imagen del evento",
                Filter = "Imágenes (*.png;*.jpg;*.jpeg;*.gif;*.webp)|*.png;*.jpg;*.jpeg;*.gif;*.webp"
            };
            return dialogo.ShowDialog() == true ? dialogo.FileName : null;
        }

        public AsyncRelayCommand SubirImagenCommand { get; }

        /// <summary>NestoAPI#690: sube (o sustituye) la imagen; pueden Tienda online y Dirección (la API lo comprueba: PermisosEventos.PuedeSubirImagen).</summary>
        public async Task SubirImagenAsync()
        {
            if (_idEdicion <= 0)
            {
                return;
            }
            string ruta = ElegirImagen?.Invoke();
            if (string.IsNullOrWhiteSpace(ruta))
            {
                return;
            }
            EventoModel conImagen = null;
            try
            {
                EstaOcupado = true;
                EventoModel evento = await _servicio.SubirImagen(_idEdicion, ruta);
                ImagenUrl = string.IsNullOrWhiteSpace(evento?.ImagenUrl) ? null : evento.ImagenUrl.Trim();
                if (Seleccionado != null && Seleccionado.Id == _idEdicion)
                {
                    Seleccionado.ImagenUrl = ImagenUrl;
                    CopiarEstadoAnuncio(evento, Seleccionado);
                }
                if (evento != null && evento.Id == _idEdicion)
                {
                    PonerEstadoAnuncio(evento);
                    conImagen = evento;
                }
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
            finally
            {
                EstaOcupado = false;
            }
            // Nesto#545: al crear el evento aún no tiene imagen, así que lo normal es que se complete aquí.
            await ProponerAnunciarAsync(conImagen);
        }

        public AsyncRelayCommand QuitarImagenCommand { get; }

        public async Task QuitarImagenAsync()
        {
            if (_idEdicion <= 0 || string.IsNullOrWhiteSpace(ImagenUrl)
                || !_dialogService.ShowConfirmationAnswer("Quitar imagen", "¿Quita la imagen del evento?"))
            {
                return;
            }
            try
            {
                EstaOcupado = true;
                await _servicio.BorrarImagen(_idEdicion);
                ImagenUrl = null;
                if (Seleccionado != null && Seleccionado.Id == _idEdicion)
                {
                    Seleccionado.ImagenUrl = null;
                }
                // Nesto#545: la API no devuelve el evento; sin imagen ya no está completo (lo exacto, al recargar).
                if (QueFalta != null && !QueFalta.Contains(FALTA_IMAGEN))
                {
                    PonerQueFalta(new[] { FALTA_IMAGEN }.Concat(QueFalta).ToList());
                }
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
            finally
            {
                EstaOcupado = false;
            }
        }

        // ---------------- Sugerencia 1332 (Reina): dosier del evento ----------------

        private DosierEventoModel _dosier;
        /// <summary>El dosier (PDF) del evento en la ficha; null si no tiene.</summary>
        public DosierEventoModel Dosier
        {
            get => _dosier;
            private set
            {
                if (SetProperty(ref _dosier, value))
                {
                    OnPropertyChanged(nameof(TextoDosier));
                    AbrirDosierCommand?.NotifyCanExecuteChanged();
                    QuitarDosierCommand?.NotifyCanExecuteChanged();
                }
            }
        }

        // NestoAPI#895: ya no sale 2 horas antes en un correo aparte, sino dos días antes en el mismo correo del recordatorio
        public const string SIN_DOSIER = "Sin dosier. Si sube un PDF, sale dos días antes, con el recordatorio, a las inscritas con la plaza pagada (o gratuita).";

        /// <summary>El mismo texto que la API (ReglasHoraInicioEvento.MENSAJE_FALTA).</summary>
        public const string FALTA_HORA_INICIO = "Falta la hora de inicio del evento: indique a qué hora vienen (o se conectan) las alumnas.";

        public const string TITULO_SUSTITUIR_DOSIER = "Sustituir dosier";
        public const string TEXTO_NO_REENVIAR_DOSIER = "No, solo a las que aún no lo han recibido";
        public const string TEXTO_CANCELAR_DOSIER = "Cancelar";

        /// <summary>«Sí, reenviar a las 3 que ya lo tienen» (en singular con 1).</summary>
        public static string TextoReenviarDosier(int enviados) =>
            enviados == 1 ? "Sí, reenviar a la que ya lo tiene" : $"Sí, reenviar a las {enviados} que ya lo tienen";

        public static string PreguntaSustituirDosier(int enviados) =>
            (enviados == 1 ? "El dosier ya le ha llegado a 1 inscrita." : $"El dosier ya les ha llegado a {enviados} inscritas.") +
            " ¿Quiere mandarles también el nuevo? Les llegará como versión actualizada.";

        /// <summary>
        /// Carlos (18/11/26): al sustituir un dosier ya enviado, se pregunta si se reenvía a las que ya lo tienen. (enviados) → true
        /// (reenviar), false (solo a las que no lo tienen) o null (cancelar). Sustituible en los tests.
        /// </summary>
        public Func<int, bool?> PreguntarReenvioDosier { get; set; }

        private bool? PreguntarReenvioDosierWpf(int enviados)
        {
            ResultadoBoton respuesta = ConfirmacionConBotones.PreguntarTres(_dialogService, TITULO_SUSTITUIR_DOSIER, PreguntaSustituirDosier(enviados),
                TextoReenviarDosier(enviados), TEXTO_NO_REENVIAR_DOSIER, TEXTO_CANCELAR_DOSIER);
            return respuesta == ResultadoBoton.OK ? true : respuesta == ResultadoBoton.No ? false : (bool?)null;
        }

        /// <summary>Lo que se ve en la ficha: el PDF, cuándo se subió, cuándo sale y a cuántas ha llegado.</summary>
        public string TextoDosier => Dosier == null ? SIN_DOSIER : Dosier.Texto(Ahora());

        /// <summary>El reloj (sustituible en los tests).</summary>
        public Func<DateTime> Ahora { get; set; } = () => DateTime.Now;

        /// <summary>Elige el PDF del dosier (null = cancelado). Sustituible en los tests.</summary>
        public Func<string> ElegirDosier { get; set; } = ElegirDosierWpf;

        private static string ElegirDosierWpf()
        {
            var dialogo = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Dosier del evento",
                Filter = "PDF (*.pdf)|*.pdf"
            };
            return dialogo.ShowDialog() == true ? dialogo.FileName : null;
        }

        /// <summary>Abre el PDF descargado con el programa de Windows (sustituible en los tests): (bytes, nombre).</summary>
        public Action<byte[], string> AbrirPdf { get; set; } = AbrirPdfConWindows;

        private static void AbrirPdfConWindows(byte[] contenido, string nombre)
        {
            string carpeta = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "NestoDosieres");
            _ = System.IO.Directory.CreateDirectory(carpeta);
            string limpio = string.Concat((string.IsNullOrWhiteSpace(nombre) ? "dosier.pdf" : nombre.Trim())
                .Select(c => System.IO.Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
            string ruta = System.IO.Path.Combine(carpeta, $"{DateTime.Now:yyyyMMddHHmmss}_{limpio}");
            System.IO.File.WriteAllBytes(ruta, contenido);
            _ = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ruta) { UseShellExecute = true });
        }

        public AsyncRelayCommand SubirDosierCommand { get; }
        public AsyncRelayCommand AbrirDosierCommand { get; }
        public AsyncRelayCommand QuitarDosierCommand { get; }

        /// <summary>Sube (o sustituye) el PDF del dosier. Quien mantiene el evento (la API lo vuelve a comprobar).</summary>
        public async Task SubirDosierAsync()
        {
            if (_idEdicion <= 0)
            {
                return;
            }
            string ruta = ElegirDosier?.Invoke();
            if (string.IsNullOrWhiteSpace(ruta))
            {
                return;
            }
            bool reenviar = false;
            if (Dosier != null && Dosier.Enviados > 0)
            {
                bool? respuesta = (PreguntarReenvioDosier ?? PreguntarReenvioDosierWpf)(Dosier.Enviados);
                if (!respuesta.HasValue)
                {
                    return;
                }
                reenviar = respuesta.Value;
            }
            try
            {
                EstaOcupado = true;
                DosierEventoModel subido = await _servicio.SubirDosier(_idEdicion, ruta, reenviar);
                Dosier = subido;
                if (Seleccionado != null && Seleccionado.Id == _idEdicion)
                {
                    Seleccionado.Dosier = subido;
                }
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
            finally
            {
                EstaOcupado = false;
            }
        }

        public async Task AbrirDosierAsync()
        {
            if (_idEdicion <= 0 || Dosier == null)
            {
                return;
            }
            try
            {
                EstaOcupado = true;
                byte[] contenido = await _servicio.DescargarDosier(_idEdicion);
                if (contenido == null || contenido.Length == 0)
                {
                    _dialogService.ShowError("Este evento ya no tiene dosier. Pulse «Recargar».");
                    return;
                }
                AbrirPdf?.Invoke(contenido, Dosier.Nombre);
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
            finally
            {
                EstaOcupado = false;
            }
        }

        public async Task QuitarDosierAsync()
        {
            if (_idEdicion <= 0 || Dosier == null
                || !_dialogService.ShowConfirmationAnswer("Quitar dosier", "¿Quita el dosier del evento? Ya no se mandará a nadie más."))
            {
                return;
            }
            try
            {
                EstaOcupado = true;
                await _servicio.BorrarDosier(_idEdicion);
                Dosier = null;
                if (Seleccionado != null && Seleccionado.Id == _idEdicion)
                {
                    Seleccionado.Dosier = null;
                }
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
            finally
            {
                EstaOcupado = false;
            }
        }

        /// <summary>«10:00», «9:30» → la hora; vacío → null. False si no se entiende.</summary>
        public static bool LeerHora(string texto, out TimeSpan? hora)
        {
            hora = null;
            if (string.IsNullOrWhiteSpace(texto))
            {
                return true;
            }
            string limpio = texto.Trim().Replace('.', ':');
            if (TimeSpan.TryParseExact(limpio, new[] { @"h\:mm", @"hh\:mm" }, System.Globalization.CultureInfo.InvariantCulture, out TimeSpan leida)
                && leida >= TimeSpan.Zero && leida < TimeSpan.FromDays(1))
            {
                hora = leida;
                return true;
            }
            return false;
        }

        private bool _estaOcupado;
        public bool EstaOcupado { get => _estaOcupado; set => SetProperty(ref _estaOcupado, value); }

        public AsyncRelayCommand CargarCommand { get; }

        public async Task CargarAsync()
        {
            try
            {
                EstaOcupado = true;
                if (_almacenUsuario == null && Configuracion != null)
                {
                    try
                    {
                        _almacenUsuario = (await Configuracion.leerParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.AlmacenPedidoVta))?.Trim() ?? string.Empty;
                    }
                    catch
                    {
                        _almacenUsuario = string.Empty;
                    }
                }
                if (_vendedorUsuario == null && Configuracion != null)
                {
                    try
                    {
                        _vendedorUsuario = (await Configuracion.leerParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.Vendedor))?.Trim() ?? string.Empty;
                    }
                    catch
                    {
                        _vendedorUsuario = string.Empty;
                    }
                    if (!_soloMisClientesDecidido)
                    {
                        _soloMisClientes = SoloMisClientesPorDefecto(TieneAcceso, _vendedorUsuario);
                        OnPropertyChanged(nameof(SoloMisClientes));
                        AplicarFiltroInscripciones();
                    }
                }
                await LeerVerAnuladasAsync();
                int? idSeleccionado = Seleccionado?.Id;
                List<EventoModel> lista = await _servicio.LeerEventos(false);
                Eventos = new ObservableCollection<EventoModel>(lista);
                Seleccionado = Eventos.FirstOrDefault(e => e.Id == idSeleccionado);
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
            finally
            {
                EstaOcupado = false;
            }
        }

        public RelayCommand NuevoCommand { get; }

        private void OnNuevo()
        {
            Seleccionado = null;
            _idEdicion = 0;
            TituloEdicion = string.Empty;
            FechaEdicion = DateTime.Today;
            ImporteSenalEdicion = SENAL_REEMBOLSABLE_DEFECTO;
            ImporteSenalNoReembolsableEdicion = SENAL_NO_REEMBOLSABLE_DEFECTO;
            PedidoMinimoCuponEdicion = 0;
            HoraInicioEdicion = null;
            HoraFinEdicion = null;
            PonenteEdicion = null;
            ImagenUrl = null;
            Dosier = null;
            ActivoEdicion = true;
            TiendaEdicion = TiendaPorCodigo(TiendaEvento.EsTiendaDeEventos(_almacenUsuario) ? _almacenUsuario : null);
            FormatoEdicion = Formatos[0];
            ProductoCursoEdicion = null;
            PlazasEdicion = null;
            LugarEdicion = null;
            EnlaceOnlineEdicion = null;
            DescripcionLargaEdicion = null;
            CargarProductosRequeridos(null);
            PonerEstadoAnuncio(null);
            Editando = true;
            OnPropertyChanged(nameof(EsNuevo));
            SubirImagenCommand.NotifyCanExecuteChanged();
            QuitarImagenCommand.NotifyCanExecuteChanged();
            CrearProductoCursoCommand.NotifyCanExecuteChanged();
            NotificarComandosDosier();
            AvisarCambioCoste();
        }

        /// <summary>Null si el evento no tiene tienda (los de antes): hay que elegirla para guardar.</summary>
        private TiendaEvento TiendaPorCodigo(string codigo) =>
            Tiendas.FirstOrDefault(t => string.Equals(t.Codigo, codigo?.Trim(), StringComparison.OrdinalIgnoreCase));

        private void CargarEdicion(EventoModel evento)
        {
            _idEdicion = evento.Id;
            TituloEdicion = evento.Titulo;
            FechaEdicion = evento.Fecha;
            ImporteSenalEdicion = evento.ImporteSenal;
            ActivoEdicion = evento.Activo;
            TiendaEdicion = TiendaPorCodigo(evento.Almacen);
            FormatoEdicion = FormatoPorValor(evento.Formato);
            ProductoCursoEdicion = evento.ProductoCurso?.Trim();
            PlazasEdicion = evento.Plazas;
            LugarEdicion = evento.Lugar;
            EnlaceOnlineEdicion = evento.EnlaceOnline?.Trim();
            DescripcionLargaEdicion = evento.DescripcionLarga;
            CargarProductosRequeridos(evento);
            HoraInicioEdicion = evento.HoraInicio?.Trim();
            HoraFinEdicion = evento.HoraFin?.Trim();
            PonenteEdicion = evento.Ponente;
            ImporteSenalNoReembolsableEdicion = evento.ImporteSenalNoReembolsable;
            PedidoMinimoCuponEdicion = evento.PedidoMinimoCupon ?? 0;
            ImagenUrl = string.IsNullOrWhiteSpace(evento.ImagenUrl) ? null : evento.ImagenUrl.Trim();
            Dosier = evento.Dosier;
            PonerEstadoAnuncio(evento);
            Editando = true;
            OnPropertyChanged(nameof(EsNuevo));
            SubirImagenCommand.NotifyCanExecuteChanged();
            QuitarImagenCommand.NotifyCanExecuteChanged();
            CrearProductoCursoCommand.NotifyCanExecuteChanged();
            NotificarComandosDosier();
            AvisarCambioCoste();
        }

        public AsyncRelayCommand GuardarCommand { get; }

        public async Task GuardarAsync()
        {
            if (!Editando)
            {
                return;
            }
            if (!TieneAcceso)
            {
                _dialogService.ShowError(SIN_PERMISO_MANTENER);
                return;
            }
            if (string.IsNullOrWhiteSpace(TituloEdicion))
            {
                _dialogService.ShowError("El evento tiene que tener un título.");
                return;
            }
            if (FechaEdicion == null)
            {
                _dialogService.ShowError("El evento tiene que tener fecha.");
                return;
            }
            if (!TiendaEvento.EsTiendaDeEventos(TiendaEdicion?.Codigo))
            {
                _dialogService.ShowError("Elija la tienda del evento (Reina o Alcobendas). También en los online: el ponente emite desde una de las dos tiendas y la factura lleva su almacén y su delegación.");
                return;
            }
            if (ImporteSenalEdicion < 0)
            {
                _dialogService.ShowError("El importe de la señal no puede ser negativo.");
                return;
            }
            if (ImporteSenalNoReembolsableEdicion < 0)
            {
                _dialogService.ShowError("El importe de la señal no reembolsable no puede ser negativo.");
                return;
            }
            if (PedidoMinimoCuponEdicion < 0)
            {
                _dialogService.ShowError("El pedido mínimo para usar el cupón no puede ser negativo (0 = con cualquier importe).");
                return;
            }
            if (ImporteMinimoProductosRequeridosEdicion < 0)
            {
                _dialogService.ShowError("El importe mínimo de compra de los productos requeridos no puede ser negativo (vacío = sin mínimo).");
                return;
            }
            if (!LeerHora(HoraInicioEdicion, out TimeSpan? horaInicio) || !LeerHora(HoraFinEdicion, out TimeSpan? horaFin))
            {
                _dialogService.ShowError("Escriba las horas como 10:00.");
                return;
            }
            // Carlos (18/11/26): no puede haber eventos sin hora de inicio (la API lo exige igual). Un evento pasado se puede guardar
            // sin ella (no se toca); uno nuevo o de hoy en adelante, no.
            if (!horaInicio.HasValue && (EsNuevo || FechaEdicion.Value.Date >= Ahora().Date))
            {
                _dialogService.ShowError(FALTA_HORA_INICIO);
                return;
            }
            if (horaInicio.HasValue && horaFin.HasValue && horaFin.Value <= horaInicio.Value)
            {
                _dialogService.ShowError("La hora de fin tiene que ser posterior a la de inicio.");
                return;
            }
            if (PlazasEdicion.HasValue && PlazasEdicion.Value <= 0)
            {
                _dialogService.ShowError("Las plazas tienen que ser más de cero (o ninguna, si no hay límite).");
                return;
            }
            if (VeEnlaceOnline && !EnlaceOnlineValido(EnlaceOnlineEdicion))
            {
                _dialogService.ShowError(ERROR_ENLACE_ONLINE);
                return;
            }
            string cambioModalidad = AvisoCambioDeModalidadConInscritos();
            if (cambioModalidad != null)
            {
                _dialogService.ShowError(cambioModalidad);
                return;
            }
            // Novedades 1233 (12/11/26): un curso por compra nació con la señal por defecto y las clientas recibieron «pague o
            // se libera la plaza». Con productos que comprar y señal, se pregunta (con «No» por defecto).
            if (CursoPorCompraConSenal
                && !_dialogService.ShowConfirmationAnswer(TITULO_CURSO_POR_COMPRA, PreguntaCursoPorCompraConSenal(), porDefectoNo: true))
            {
                return;
            }
            EventoModel guardadoParaAnunciar = null;
            try
            {
                EstaOcupado = true;
                EventoModel guardado = await _servicio.GuardarEvento(new EventoModel
                {
                    Id = _idEdicion,
                    Empresa = Constantes.Empresas.EMPRESA_DEFECTO,
                    Titulo = TituloEdicion.Trim(),
                    Fecha = FechaEdicion.Value.Date,
                    ImporteSenal = ImporteSenalEdicion,
                    Activo = ActivoEdicion,
                    Almacen = TiendaEdicion?.Codigo,
                    Formato = FormatoEdicion?.Valor ?? EventoModel.FORMATO_PRESENCIAL,
                    ProductoCurso = Limpiar(ProductoCursoEdicion),
                    Plazas = PlazasEdicion,
                    Lugar = Limpiar(LugarEdicion),
                    EnlaceOnline = EnlaceOnlineParaGuardar(),
                    DescripcionLarga = Limpiar(DescripcionLargaEdicion),
                    HoraInicio = horaInicio.HasValue ? horaInicio.Value.ToString(@"hh\:mm") : null,
                    HoraFin = horaFin.HasValue ? horaFin.Value.ToString(@"hh\:mm") : null,
                    Ponente = Limpiar(PonenteEdicion),
                    ImporteSenalNoReembolsable = ImporteSenalNoReembolsableParaGuardar(),
                    PedidoMinimoCupon = PedidoMinimoCuponEdicion,
                    ProductosRequeridos = ProductosRequeridosParaGuardar(),
                    ProductosRequeridosModo = ModoProductosParaGuardar(),
                    ImporteMinimoProductosRequeridos = ImporteMinimoProductosRequeridosParaGuardar()
                });
                List<EventoModel> lista = await _servicio.LeerEventos(false);
                Eventos = new ObservableCollection<EventoModel>(lista);
                Seleccionado = Eventos.FirstOrDefault(e => e.Id == guardado?.Id);
                // Nesto#545: si con lo guardado ya está completo y no se ha anunciado, la pregunta hace de aviso de guardado.
                guardadoParaAnunciar = guardado;
                // Novedades 1233: al pasar a gratuito la API convierte las reservas sin pagar (y recupera las caducadas si caben)
                // y lo cuenta: se dice tal cual y se releen los inscritos, que han cambiado.
                string pasoAGratuito = guardado?.MensajePasoAGratuito?.Trim();
                if (!string.IsNullOrEmpty(pasoAGratuito))
                {
                    _dialogService.ShowNotification(TITULO_PASO_A_GRATUITO, pasoAGratuito);
                    await CargarInscripcionesAsync();
                }
                else if (!TocaPreguntarSiAnunciar(guardado))
                {
                    _dialogService.ShowNotification("Evento guardado", $"Guardado el evento «{guardado?.Titulo}» del {guardado?.Fecha:dd/MM/yyyy}.");
                }
            }
            catch (Exception ex)
            {
                // Novedades 1132 (Paloma, 09/11/26): tras un rechazo la ficha se queda con lo escrito (para corregirlo) y la
                // lista con lo guardado; sin decirlo, parecía que la ficha no cargaba los importes del evento.
                _dialogService.ShowError(_idEdicion > 0 ? $"{ex.Message}{Environment.NewLine}{Environment.NewLine}{AVISO_NO_GUARDADO}" : ex.Message);
            }
            finally
            {
                EstaOcupado = false;
            }
            await ProponerAnunciarAsync(guardadoParaAnunciar);
        }

        private static string Limpiar(string texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

        // ---------------- Novedades 1233 (12/11/26): curso por compra con señal por error ----------------

        public const string TITULO_CURSO_POR_COMPRA = "Curso por compra";
        /// <summary>Novedades 1233: el aviso con lo que ha pasado a las inscripciones al poner el evento sin coste.</summary>
        public const string TITULO_PASO_A_GRATUITO = "Evento sin coste";

        /// <summary>
        /// La no reembolsable que se manda. Con productos que comprar, siempre explícita (vacía = 0): si no viniera, la API
        /// pondría 60 € al crear. Sin productos, como siempre (vacía no se manda). La reembolsable se manda siempre.
        /// </summary>
        public decimal? ImporteSenalNoReembolsableParaGuardar() =>
            HayProductosRequeridos ? ImporteSenalNoReembolsableEdicion ?? 0 : ImporteSenalNoReembolsableEdicion;

        /// <summary>
        /// La no reembolsable con la que quedará el evento: la escrita; vacía con productos, 0; vacía sin productos, la que
        /// pone la API al crear (60 €) o la guardada al modificar.
        /// </summary>
        private decimal SenalNoReembolsableQueQueda()
        {
            if (ImporteSenalNoReembolsableParaGuardar() is decimal escrita)
            {
                return escrita;
            }
            if (_idEdicion <= 0)
            {
                return SENAL_NO_REEMBOLSABLE_DEFECTO;
            }
            EventoModel guardado = Seleccionado?.Id == _idEdicion ? Seleccionado : Eventos?.FirstOrDefault(e => e.Id == _idEdicion);
            return guardado?.ImporteSenalNoReembolsable ?? 0;
        }

        /// <summary>Las dos señales a 0 (con lo que se va a guardar).</summary>
        public bool EventoSinCoste => ImporteSenalEdicion <= 0 && SenalNoReembolsableQueQueda() <= 0;

        /// <summary>«100,00 €», «60,00 € no reembolsable» o «100,00 € reembolsable o 60,00 € no reembolsable».</summary>
        private string DescripcionSenales()
        {
            decimal noReembolsable = SenalNoReembolsableQueQueda();
            if (ImporteSenalEdicion > 0 && noReembolsable > 0)
            {
                return $"{ImporteSenalEdicion:C} reembolsable o {noReembolsable:C} no reembolsable";
            }
            return ImporteSenalEdicion > 0 ? $"{ImporteSenalEdicion:C}" : $"{noReembolsable:C} no reembolsable";
        }

        /// <summary>Lo que se ve en la ficha antes de guardar: «Sin coste» o «Con señal de …».</summary>
        public string TextoCosteEvento => EventoSinCoste
            ? "Sin coste: quien se inscriba no paga nada."
            : $"Con señal de {DescripcionSenales()}: quien se inscriba tendrá que pagarla.";

        /// <summary>Tiene productos que comprar y, además, señal: casi siempre es un error (Novedades 1233).</summary>
        public bool CursoPorCompraConSenal => HayProductosRequeridos && !EventoSinCoste;

        public string PreguntaCursoPorCompraConSenal() =>
            $"Este curso se gana comprando productos, pero además tiene señal de {DescripcionSenales()}: quien se inscriba tendrá que pagarla. ¿Es correcto?";

        private void AvisarCambioCoste()
        {
            OnPropertyChanged(nameof(EventoSinCoste));
            OnPropertyChanged(nameof(TextoCosteEvento));
            OnPropertyChanged(nameof(CursoPorCompraConSenal));
        }

        /// <summary>Un evento nuevo con las señales que pone la pantalla (100 € y 60 €, o la no reembolsable vacía).</summary>
        private bool SenalesPorDefectoDeLaPantalla =>
            EsNuevo && ImporteSenalEdicion == SENAL_REEMBOLSABLE_DEFECTO
            && (ImporteSenalNoReembolsableEdicion == null || ImporteSenalNoReembolsableEdicion == SENAL_NO_REEMBOLSABLE_DEFECTO);

        /// <summary>
        /// Novedades 1233: al añadir el primer producto que comprar a un evento nuevo que sigue con la señal por defecto,
        /// propone dejarlo sin coste (las dos señales a 0). Con «No», se queda la señal (y al guardar se vuelve a preguntar).
        /// </summary>
        private void ProponerSinCoste()
        {
            if (!SenalesPorDefectoDeLaPantalla)
            {
                return;
            }
            if (_dialogService.ShowConfirmationAnswer(TITULO_CURSO_POR_COMPRA,
                $"Ha puesto productos que hay que comprar para apuntarse, pero el evento sigue con la señal por defecto ({DescripcionSenales()}). " +
                "¿Lo deja sin coste (las dos señales a 0)?"))
            {
                ImporteSenalEdicion = 0;
                ImporteSenalNoReembolsableEdicion = 0;
            }
        }

        public const string AVISO_NO_GUARDADO =
            "No se ha guardado ningún cambio: la ficha sigue con lo que usted ha escrito y la lista de eventos, con lo guardado. " +
            "Pulse «Recargar» para volver a ver en la ficha lo guardado.";

        /// <summary>
        /// Novedades 1132 (Paloma, 09/11/26, evento 6): con plazas ocupadas, la API no deja que un evento gratuito pase a ser de
        /// pago (NestoAPI#690). Se avisa antes de llamarla, diciendo qué hacer. Null si el cambio se puede intentar guardar (o es
        /// un evento nuevo). Novedades 1233 (12/11/26): de pago a gratuito ya no se frena aquí: la API convierte las reservas sin
        /// pagar en inscritas sin coste (y lo dice al guardar) o lo rechaza con su motivo si alguna tiene dinero o documentos.
        /// </summary>
        internal string AvisoCambioDeModalidadConInscritos()
        {
            if (_idEdicion <= 0)
            {
                return null;
            }
            EventoModel guardado = Seleccionado?.Id == _idEdicion ? Seleccionado : Eventos?.FirstOrDefault(e => e.Id == _idEdicion);
            if (guardado == null || guardado.PlazasOcupadas <= 0)
            {
                return null;
            }
            bool eraGratuito = guardado.ImporteSenal <= 0 && (guardado.ImporteSenalNoReembolsable ?? 0) <= 0;
            // Sin no reembolsable (API de antes de #690) no se manda y se queda la guardada
            decimal noReembolsable = ImporteSenalNoReembolsableEdicion ?? guardado.ImporteSenalNoReembolsable ?? 0;
            bool seraGratuito = ImporteSenalEdicion <= 0 && noReembolsable <= 0;
            if (!eraGratuito || seraGratuito)
            {
                return null;
            }
            string plazas = guardado.PlazasOcupadas == 1 ? "1 plaza ocupada" : $"{guardado.PlazasOcupadas} plazas ocupadas";
            string explicacion = $"No se puede guardar: el evento ya tiene {plazas} por inscripciones gratuitas y, con señal, pasaría a ser de pago. " +
                "Si tiene que ser de pago, anule antes esas inscripciones o cree otro evento con su señal.";
            return $"{explicacion}{Environment.NewLine}{Environment.NewLine}{AVISO_NO_GUARDADO}";
        }

        // ---------------- Nesto#567 (NestoAPI#732): gratuitos por compra ----------------

        /// <summary>«Basta con uno de estos productos» (Alguno, por defecto) o «Hacen falta todos» (Todos).</summary>
        public List<OpcionEvento> ModosProductosRequeridos { get; } = new()
        {
            new(EventoModel.MODO_PRODUCTOS_ALGUNO, "Basta con uno de estos productos"),
            new(EventoModel.MODO_PRODUCTOS_TODOS, "Hacen falta todos")
        };

        private OpcionEvento _modoProductosEdicion;
        public OpcionEvento ModoProductosEdicion
        {
            get => _modoProductosEdicion ?? ModosProductosRequeridos[0];
            set => SetProperty(ref _modoProductosEdicion, value);
        }

        /// <summary>Los productos que hay que haber comprado o pedido para apuntarse (vacía = no exige compra).</summary>
        public ObservableCollection<ProductoRequeridoEventoModel> ProductosRequeridosEdicion { get; } = new();

        private ProductoRequeridoEventoModel _productoRequeridoSeleccionado;
        public ProductoRequeridoEventoModel ProductoRequeridoSeleccionado
        {
            get => _productoRequeridoSeleccionado;
            set
            {
                if (SetProperty(ref _productoRequeridoSeleccionado, value))
                {
                    QuitarProductoRequeridoCommand?.NotifyCanExecuteChanged();
                }
            }
        }

        private string _productoRequeridoNuevo;
        /// <summary>La referencia que se va a añadir a la lista.</summary>
        public string ProductoRequeridoNuevo
        {
            get => _productoRequeridoNuevo;
            set
            {
                if (SetProperty(ref _productoRequeridoNuevo, value))
                {
                    AnadirProductoRequeridoCommand?.NotifyCanExecuteChanged();
                }
            }
        }

        /// <summary>
        /// Nesto#608: lo que NO abre la lista del autocompletado de productos de «Hay que comprar» (AutocompleteBehavior,
        /// PatronSinBusqueda): solo cifras, es decir, una referencia numérica o un código de barras leído con la pistola.
        /// Así el Intro del lector añade ese producto directamente y no el primero de la lista.
        /// </summary>
        public const string PATRON_SIN_LISTA_PRODUCTOS_REQUERIDOS = @"^\d+$";

        /// <summary>Lo leído del evento, para mandar la lista y el modo solo si se han tocado.</summary>
        private List<string> _productosRequeridosLeidos = new();
        private string _modoProductosLeido = EventoModel.MODO_PRODUCTOS_ALGUNO;

        private AsyncRelayCommand _anadirProductoRequeridoCommand;
        public AsyncRelayCommand AnadirProductoRequeridoCommand => _anadirProductoRequeridoCommand ??=
            new AsyncRelayCommand(AnadirProductoRequeridoAsync, () => !string.IsNullOrWhiteSpace(ProductoRequeridoNuevo));

        private RelayCommand _quitarProductoRequeridoCommand;
        public RelayCommand QuitarProductoRequeridoCommand => _quitarProductoRequeridoCommand ??=
            new RelayCommand(() =>
            {
                if (ProductoRequeridoSeleccionado != null)
                {
                    ProductosRequeridosEdicion.Remove(ProductoRequeridoSeleccionado);
                    ProductoRequeridoSeleccionado = null;
                }
            }, () => ProductoRequeridoSeleccionado != null);

        /// <summary>
        /// Añade el producto (con su nombre) si existe, por su referencia o por un código de barras (Nesto#604); si ya está en
        /// la lista, no lo repite.
        /// </summary>
        public async Task AnadirProductoRequeridoAsync()
        {
            string referencia = Limpiar(ProductoRequeridoNuevo);
            if (referencia == null)
            {
                return;
            }
            if (EstaEnProductosRequeridos(referencia))
            {
                ProductoRequeridoNuevo = null;
                return;
            }
            string nombre = null;
            List<ProductoCursoModel> encontrados = null;
            try
            {
                EstaOcupado = true;
                encontrados = await _servicio.BuscarProductoRequerido(referencia) ?? new List<ProductoCursoModel>();
            }
            catch
            {
                // Sin el nombre se añade igual: al guardar, la API comprueba que exista.
            }
            finally
            {
                EstaOcupado = false;
            }
            if (encontrados != null)
            {
                if (encontrados.Count == 0)
                {
                    _dialogService.ShowError($"No existe el producto {referencia}: revise la referencia o el código de barras.");
                    return;
                }
                ProductoCursoModel producto = encontrados[0];
                if (encontrados.Count > 1)
                {
                    // Nesto#647: el código lo llevan varios productos: se pregunta cuál es (el selector común)
                    string elegido = await ElectorProductoCodigoBarras.ElegirAsync(_dialogService,
                        encontrados.Select(p => new ControlesUsuario.Models.ProductoCodigoBarrasDuplicado { Producto = p.Producto?.Trim(), Nombre = p.Nombre?.Trim() }),
                        referencia);
                    producto = string.IsNullOrEmpty(elegido)
                        ? null
                        : encontrados.FirstOrDefault(p => string.Equals(p.Producto?.Trim(), elegido, StringComparison.OrdinalIgnoreCase));
                    if (producto == null)
                    {
                        return;
                    }
                }
                nombre = producto.Nombre?.Trim();
                referencia = string.IsNullOrWhiteSpace(producto.Producto) ? referencia : producto.Producto.Trim();
            }
            if (!EstaEnProductosRequeridos(referencia))
            {
                bool esElPrimero = ProductosRequeridosEdicion.Count == 0;
                ProductosRequeridosEdicion.Add(new ProductoRequeridoEventoModel { Producto = referencia, Nombre = nombre });
                if (esElPrimero)
                {
                    ProponerSinCoste();
                }
            }
            ProductoRequeridoNuevo = null;
        }

        private bool EstaEnProductosRequeridos(string referencia) =>
            ProductosRequeridosEdicion.Any(p => string.Equals(p.Producto?.Trim(), referencia, StringComparison.OrdinalIgnoreCase));

        private void CargarProductosRequeridos(EventoModel evento)
        {
            ProductosRequeridosEdicion.Clear();
            foreach (ProductoRequeridoEventoModel producto in evento?.ProductosRequeridos ?? new List<ProductoRequeridoEventoModel>())
            {
                if (!string.IsNullOrWhiteSpace(producto?.Producto))
                {
                    ProductosRequeridosEdicion.Add(new ProductoRequeridoEventoModel { Producto = producto.Producto.Trim(), Nombre = producto.Nombre });
                }
            }
            _productosRequeridosLeidos = ProductosRequeridosEdicion.Select(p => p.Producto.ToUpperInvariant()).ToList();
            _modoProductosLeido = evento?.HacenFaltaTodos == true ? EventoModel.MODO_PRODUCTOS_TODOS : EventoModel.MODO_PRODUCTOS_ALGUNO;
            ModoProductosEdicion = ModosProductosRequeridos.First(m => m.Valor == _modoProductosLeido);
            _importeMinimoProductosRequeridosLeido = evento?.ImporteMinimoProductosRequeridos > 0 ? evento.ImporteMinimoProductosRequeridos : null;
            ImporteMinimoProductosRequeridosEdicion = _importeMinimoProductosRequeridosLeido;
            ProductoRequeridoNuevo = null;
            ProductoRequeridoSeleccionado = null;
        }

        /// <summary>La lista para el PUT/POST: null si no se ha tocado (la API no la toca); si no, la completa ([] quita el requisito).</summary>
        public List<ProductoRequeridoEventoModel> ProductosRequeridosParaGuardar()
        {
            List<string> ahora = ProductosRequeridosEdicion.Select(p => p.Producto.Trim().ToUpperInvariant()).ToList();
            bool cambiada = _idEdicion == 0
                ? ahora.Any()
                : !ahora.OrderBy(p => p).SequenceEqual(_productosRequeridosLeidos.OrderBy(p => p));
            return cambiada || ModoProductosParaGuardar() != null
                ? ProductosRequeridosEdicion.Select(p => new ProductoRequeridoEventoModel { Producto = p.Producto.Trim() }).ToList()
                : null;
        }

        // ---------------- NestoAPI#843 (Carlos 09/11/26): importe mínimo de compra de los productos requeridos ----------------

        /// <summary>¿Hay productos que comprar? Sin ellos el importe mínimo no se edita (y, si lo había, se quita al guardar).</summary>
        public bool HayProductosRequeridos => ProductosRequeridosEdicion.Count > 0;

        private decimal? _importeMinimoProductosRequeridosEdicion;
        /// <summary>
        /// Lo que el cliente tiene que haber comprado o pedido de los productos requeridos (base imponible, por asistente) para
        /// inscribirse. Vacío = sin mínimo: basta con haber comprado uno (o todos, según el modo).
        /// </summary>
        public decimal? ImporteMinimoProductosRequeridosEdicion
        {
            get => _importeMinimoProductosRequeridosEdicion;
            set => SetProperty(ref _importeMinimoProductosRequeridosEdicion, value);
        }

        private decimal? _importeMinimoProductosRequeridosLeido;

        /// <summary>El importe mínimo para el PUT/POST: null si no ha cambiado (no se toca); 0 para quitarlo (vacío o sin productos).</summary>
        public decimal? ImporteMinimoProductosRequeridosParaGuardar()
        {
            decimal? ahora = HayProductosRequeridos && ImporteMinimoProductosRequeridosEdicion > 0
                ? Math.Round(ImporteMinimoProductosRequeridosEdicion.Value, 2, MidpointRounding.AwayFromZero)
                : null;
            return ahora == _importeMinimoProductosRequeridosLeido ? null : ahora ?? 0;
        }

        /// <summary>El modo para el PUT/POST: null si no ha cambiado (con la API de antes, que no lo conoce, no se manda).</summary>
        public string ModoProductosParaGuardar()
        {
            string modo = ModoProductosEdicion?.Valor ?? EventoModel.MODO_PRODUCTOS_ALGUNO;
            return modo == _modoProductosLeido ? null : modo;
        }

        // ---------------- Nesto#545 (NestoAPI#692): anunciar el evento en las apps ----------------

        /// <summary>Lo que dice la API cuando falta la imagen (se añade aquí al quitarla, porque BorrarImagen no devuelve el evento).</summary>
        public const string FALTA_IMAGEN = "la imagen";

        private List<string> _queFalta;
        /// <summary>Lo que falta para anunciarlo (de la API); null con la API de antes o sin evento.</summary>
        public List<string> QueFalta { get => _queFalta; private set => SetProperty(ref _queFalta, value); }

        private bool _completo;
        public bool Completo { get => _completo; private set => SetProperty(ref _completo, value); }

        private DateTime? _anunciadoFecha;
        public DateTime? AnunciadoFecha
        {
            get => _anunciadoFecha;
            private set
            {
                if (SetProperty(ref _anunciadoFecha, value))
                {
                    OnPropertyChanged(nameof(PuedeAnunciarOtraVez));
                    OnPropertyChanged(nameof(TextoUltimoAnuncio));
                    AnunciarOtraVezCommand?.NotifyCanExecuteChanged();
                }
            }
        }

        private string _anunciadoUsuario;
        public string AnunciadoUsuario
        {
            get => _anunciadoUsuario;
            private set
            {
                if (SetProperty(ref _anunciadoUsuario, value))
                {
                    OnPropertyChanged(nameof(TextoUltimoAnuncio));
                }
            }
        }

        /// <summary>«Para anunciarlo en las apps falta: la imagen, el ponente.»; vacío si está completo (o con la API de antes).</summary>
        public string TextoQueFalta => TextoFalta(Completo, QueFalta);

        public bool HayQueFalta => !string.IsNullOrEmpty(TextoQueFalta);

        public static string TextoFalta(bool completo, IEnumerable<string> queFalta)
        {
            List<string> partes = queFalta?.Where(f => !string.IsNullOrWhiteSpace(f)).Select(f => f.Trim()).ToList();
            if (completo || partes == null || !partes.Any())
            {
                return string.Empty;
            }
            string lista = string.Join(", ", partes);
            return $"Para anunciarlo en las apps falta: {lista}{(lista.EndsWith(".") ? string.Empty : ".")}";
        }

        /// <summary>«Anunciado el 22/10/2026 a las 10:15 por carlos»; vacío si no se ha anunciado.</summary>
        public string TextoUltimoAnuncio => TextoAnuncio(AnunciadoFecha, AnunciadoUsuario);

        public static string TextoAnuncio(DateTime? fecha, string usuario)
        {
            if (!fecha.HasValue)
            {
                return string.Empty;
            }
            string quien = string.IsNullOrWhiteSpace(usuario) ? string.Empty : $" por {usuario.Trim()}";
            return $"Anunciado el {fecha.Value:dd/MM/yyyy} a las {fecha.Value:HH:mm}{quien}";
        }

        /// <summary>«Anunciar otra vez»: solo de un evento guardado que ya se anunció.</summary>
        public bool PuedeAnunciarOtraVez => _idEdicion > 0 && AnunciadoFecha.HasValue && PuedeAnunciar(Configuracion);

        private void PonerEstadoAnuncio(EventoModel evento)
        {
            Completo = evento?.Completo ?? false;
            PonerQueFalta(evento?.QueFalta);
            AnunciadoUsuario = evento?.AnunciadoUsuario;
            AnunciadoFecha = evento?.AnunciadoFecha;
            OnPropertyChanged(nameof(PuedeAnunciarOtraVez));
            AnunciarOtraVezCommand?.NotifyCanExecuteChanged();
        }

        private void PonerQueFalta(List<string> queFalta)
        {
            QueFalta = queFalta;
            if (queFalta != null && queFalta.Any(f => !string.IsNullOrWhiteSpace(f)))
            {
                Completo = false;
            }
            OnPropertyChanged(nameof(TextoQueFalta));
            OnPropertyChanged(nameof(HayQueFalta));
        }

        private static void CopiarEstadoAnuncio(EventoModel origen, EventoModel destino)
        {
            if (origen == null || destino == null || origen.Id != destino.Id)
            {
                return;
            }
            destino.Completo = origen.Completo;
            destino.QueFalta = origen.QueFalta;
            destino.AnunciadoFecha = origen.AnunciadoFecha;
            destino.AnunciadoUsuario = origen.AnunciadoUsuario;
        }

        /// <summary>Se pregunta si anunciarlo cuando está completo y no se ha anunciado nunca.</summary>
        public static bool HayQuePreguntarSiAnunciar(EventoModel evento) =>
            evento != null && evento.Id > 0 && evento.Completo && !evento.AnunciadoFecha.HasValue;

        /// <summary>
        /// Carlos (27/10/26): una pregunta por evento. Si se contesta «No», no se vuelve a preguntar en cada guardado de
        /// ese evento en esta sesión de Nesto; queda «Anunciar otra vez…» (o volver a abrir Nesto) para hacerlo después.
        /// </summary>
        private readonly HashSet<int> _eventosQueNoQuisieronAnunciar = new HashSet<int>();

        /// <summary>Si toca preguntar por este evento ahora: está completo, sin anunciar y no se ha dicho ya que no.</summary>
        public bool TocaPreguntarSiAnunciar(EventoModel evento) =>
            PuedeAnunciar(Configuracion) && HayQuePreguntarSiAnunciar(evento) && !_eventosQueNoQuisieronAnunciar.Contains(evento.Id);

        /// <summary>
        /// Carlos (29/10/26): anuncian Tienda online o Dirección (e Informática), no las tiendas ni Administración. Tienda online
        /// es quien completa el evento con la foto; a los demás no se les pregunta (la API lo rechazaría).
        /// </summary>
        public static bool PuedeAnunciar(IConfiguracion configuracion) =>
            configuracion != null && (configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.TIENDA_ON_LINE)
                || configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION)
                || configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.INFORMATICA));

        public const string TITULO_ANUNCIAR = "Anunciar el evento";
        public const string PREGUNTA_ANUNCIAR = "El evento está completo. ¿Quiere anunciarlo en las apps?";

        /// <summary>
        /// Tras guardar o subir la imagen: si el evento ya está completo y no se ha anunciado, pregunta (con «No» por
        /// defecto) y, con Sí, lo anuncia.
        /// </summary>
        private async Task ProponerAnunciarAsync(EventoModel evento)
        {
            if (!TocaPreguntarSiAnunciar(evento))
            {
                return;
            }
            if (!_dialogService.ShowConfirmationAnswer(TITULO_ANUNCIAR, PREGUNTA_ANUNCIAR, porDefectoNo: true))
            {
                _eventosQueNoQuisieronAnunciar.Add(evento.Id);
                return;
            }
            await AnunciarAsync(evento.Id, otraVez: false, reclamo: null);
        }

        private async Task AnunciarAsync(int eventoId, bool otraVez, string reclamo)
        {
            try
            {
                EstaOcupado = true;
                AnuncioEventoModel anuncio = await _servicio.Anunciar(eventoId, otraVez, reclamo);
                if (anuncio != null)
                {
                    DateTime? fecha = anuncio.AnunciadoFecha ?? DateTime.Now;
                    EventoModel enLista = Eventos.FirstOrDefault(e => e.Id == eventoId);
                    if (enLista != null)
                    {
                        enLista.AnunciadoFecha = fecha;
                        enLista.AnunciadoUsuario = anuncio.AnunciadoUsuario;
                    }
                    if (_idEdicion == eventoId)
                    {
                        AnunciadoUsuario = anuncio.AnunciadoUsuario;
                        AnunciadoFecha = fecha;
                    }
                }
                _dialogService.ShowNotification(TITULO_ANUNCIAR, anuncio?.TextoParaUsuario ?? "Anunciado.");
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
            finally
            {
                EstaOcupado = false;
            }
        }

        public AsyncRelayCommand AnunciarOtraVezCommand { get; }

        /// <summary>
        /// «Anunciar otra vez»: abre el diálogo con cuándo se anunció la última vez y los reclamos que propone la API, y
        /// anuncia con el reclamo elegido o escrito (obligatorio, hasta 60 caracteres).
        /// </summary>
        public async Task AnunciarOtraVezAsync()
        {
            if (!PuedeAnunciarOtraVez)
            {
                return;
            }
            int eventoId = _idEdicion;
            ResultadoDialogo resultado;
            try
            {
                resultado = await _dialogService.ShowDialogAsync(AnunciarEventoDialogViewModel.NOMBRE, new ParametrosDialogo
                {
                    { AnunciarEventoDialogViewModel.PARAMETRO_EVENTO_ID, eventoId },
                    { AnunciarEventoDialogViewModel.PARAMETRO_EVENTO, TituloEdicion?.Trim() },
                    { AnunciarEventoDialogViewModel.PARAMETRO_ULTIMO_ANUNCIO, TextoUltimoAnuncio }
                });
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
                return;
            }
            if (resultado?.Result != ResultadoBoton.OK)
            {
                return;
            }
            string reclamo = resultado.Parameters != null && resultado.Parameters.ContainsKey(AnunciarEventoDialogViewModel.PARAMETRO_RECLAMO)
                ? resultado.Parameters.GetValue<string>(AnunciarEventoDialogViewModel.PARAMETRO_RECLAMO)
                : null;
            string error = AnunciarEventoDialogViewModel.ValidarReclamo(reclamo);
            if (error != null)
            {
                _dialogService.ShowError(error);
                return;
            }
            await AnunciarAsync(eventoId, otraVez: true, reclamo: reclamo.Trim());
        }

        public AsyncRelayCommand ComprobarProductoCommand { get; }

        /// <summary>Enseña el nombre y el IVA de la referencia del curso (los cursos se facturan exentos, EX).</summary>
        public async Task ComprobarProductoAsync()
        {
            string referencia = Limpiar(ProductoCursoEdicion);
            if (referencia == null)
            {
                return;
            }
            try
            {
                EstaOcupado = true;
                ProductoCursoModel producto = await _servicio.LeerProductoCurso(referencia);
                if (producto == null)
                {
                    NombreProductoCurso = $"No existe el producto {referencia}: dé de alta antes la referencia del curso (exenta de IVA).";
                    return;
                }
                string grupo = producto.Grupo?.Trim();
                if (!string.IsNullOrEmpty(grupo) && !string.Equals(grupo, ProductoCursoModel.GRUPO_CURSOS, StringComparison.OrdinalIgnoreCase))
                {
                    NombreProductoCurso = $"La referencia {referencia} ({producto.Nombre?.Trim()}) es del grupo {grupo}, no de cursos ({ProductoCursoModel.GRUPO_CURSOS}): escriba una referencia de curso o pulse «Crear referencia».";
                    return;
                }
                string iva = producto.Iva?.Trim();
                NombreProductoCurso = string.Equals(iva, "EX", StringComparison.OrdinalIgnoreCase)
                    ? $"{producto.Nombre?.Trim()} (exento)"
                    : $"{producto.Nombre?.Trim()}. Atención: tiene IVA {iva}; los cursos se facturan exentos (EX).";
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
            finally
            {
                EstaOcupado = false;
            }
        }

        public AsyncRelayCommand CrearProductoCursoCommand { get; }

        /// <summary>
        /// Nesto#517 (Carlos 22/10/26): crea en la API la referencia del curso de cada modalidad con importe (la reembolsable,
        /// «EVENTO» + Id a 5 cifras; la no reembolsable, con «NR») y la pone en el evento: la reembolsable si la hay y, si
        /// no, la no reembolsable (el evento tiene un solo campo de curso). Hay que guardar el evento después. Solo con el
        /// evento ya guardado (con Id) y sin una referencia forzada (<see cref="TieneReferenciaForzada"/>: esa sirve para
        /// todas las modalidades, así que no se crea la NR).
        /// </summary>
        public async Task CrearProductoCursoAsync()
        {
            if (!Editando || _idEdicion <= 0 || TieneReferenciaForzada)
            {
                return;
            }
            List<string> modalidades = new();
            if (ImporteSenalEdicion > 0)
            {
                modalidades.Add(InscribirEventoModel.MODALIDAD_REEMBOLSABLE);
            }
            if (ImporteSenalNoReembolsableEdicion > 0)
            {
                modalidades.Add(InscribirEventoModel.MODALIDAD_NO_REEMBOLSABLE);
            }
            if (!modalidades.Any())
            {
                _dialogService.ShowError("El evento es gratuito (las dos señales a 0): no necesita referencia de curso.");
                return;
            }
            int idEvento = _idEdicion;
            List<ProductoCursoCreadoModel> creados = new();
            try
            {
                EstaOcupado = true;
                foreach (string modalidad in modalidades)
                {
                    ProductoCursoCreadoModel creado = await _servicio.CrearProductoCurso(idEvento, modalidad);
                    if (creado != null && !string.IsNullOrWhiteSpace(creado.Producto))
                    {
                        creados.Add(creado);
                    }
                }
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message); // «No se pudo crear la referencia del curso: …» (EventosService)
            }
            finally
            {
                EstaOcupado = false;
            }
            if (!creados.Any() || _idEdicion != idEvento)
            {
                return;
            }
            ProductoCursoEdicion = creados.First().Producto.Trim();
            NombreProductoCurso = string.Join(" ", creados.Select(c =>
                $"{c.Producto.Trim()} ({c.Nombre?.Trim()}) {(c.Creado ? "creada" : "ya existía")}.")) + " Guarde el evento para que quede asociada.";
        }

        // ---------------- Nesto#517: inscritos del evento seleccionado ----------------

        private ObservableCollection<InscripcionEventoModel> _inscripciones = new();
        public ObservableCollection<InscripcionEventoModel> Inscripciones
        {
            get => _inscripciones;
            private set
            {
                if (SetProperty(ref _inscripciones, value))
                {
                    AplicarFiltroInscripciones();
                    OnPropertyChanged(nameof(ResumenInscripciones));
                    OnPropertyChanged(nameof(SePuedePasarLista));
                    OnPropertyChanged(nameof(SeOfreceListaAsistencia));
                    OnPropertyChanged(nameof(VeCasillaAsistencia));
                    OnPropertyChanged(nameof(AvisoListaAsistencia));
                    GuardarAsistenciaCommand.NotifyCanExecuteChanged();
                    ImprimirListaCommand?.NotifyCanExecuteChanged();
                }
            }
        }

        // ---------------- Sugerencia 1362 (Pilar, 19/11/26): imprimir la lista para pasar lista ----------------

        /// <summary>Internal para los tests (en producción, el FlowDocument + PrintDialog de Windows).</summary>
        internal IImpresoraListaAsistencia ImpresoraLista { get; set; } = new ImpresoraListaAsistencia();

        /// <summary>«Imprimir lista»: una fila por inscripción no anulada del evento (todas las cargadas, no solo las filtradas).</summary>
        public RelayCommand ImprimirListaCommand { get; }

        internal void ImprimirLista()
        {
            EventoModel evento = Seleccionado;
            if (evento == null || ImpresoraLista == null)
            {
                return;
            }
            try
            {
                _ = ImpresoraLista.Imprimir(evento, Inscripciones.ToList());
            }
            catch (Exception ex)
            {
                _dialogService.ShowError($"No se ha podido imprimir la lista de «{evento.Titulo}»: {ex.Message}");
            }
        }

        private InscripcionEventoModel _inscripcionSeleccionada;
        public InscripcionEventoModel InscripcionSeleccionada
        {
            get => _inscripcionSeleccionada;
            set
            {
                InscripcionEventoModel anterior = _inscripcionSeleccionada;
                if (SetProperty(ref _inscripcionSeleccionada, value))
                {
                    // Nesto#572: la tarjeta seleccionada se despliega y la anterior se pliega (así la lista sigue legible).
                    if (anterior != null)
                    {
                        anterior.Desplegada = false;
                    }
                    if (value != null)
                    {
                        value.Desplegada = true;
                    }
                    if (value != null)
                    {
                        FormaPagoPago = value.FormaPago != null && FormasPago.Contains(value.FormaPago.Trim())
                            ? value.FormaPago.Trim()
                            : MarcarPagoInscripcionModel.TRANSFERENCIA;
                        ImportePago = Seleccionado?.ImporteSenal;
                        FechaPagoEdicion = DateTime.Today;
                    }
                    NotificarComandosInscripcion();
                    OnPropertyChanged(nameof(MensajeFacturacion));
                    if (value != null)
                    {
                        _ = CargarPersonasContactoAsync(value);
                    }
                }
            }
        }

        // ---------------- Nesto#566 (NestoAPI#731): la persona que asiste ----------------

        /// <summary>Las personas de contacto ya leídas, por «empresa/cliente/contacto» (no se piden otra vez en la sesión de la pantalla).</summary>
        private readonly Dictionary<string, List<PersonaContactoEventoModel>> _personasPorContacto = new();

        private static string ClavePersonas(InscripcionEventoModel inscripcion) =>
            $"{inscripcion.Empresa?.Trim()}/{inscripcion.Cliente?.Trim()}/{inscripcion.Contacto?.Trim()}";

        /// <summary>
        /// Rellena el combo «Asiste» de la inscripción con las personas de contacto de su cliente y contacto (GET
        /// api/Eventos/PersonasContacto). Un fallo no molesta: el combo se queda con la persona que ya tuviera.
        /// </summary>
        public async Task CargarPersonasContactoAsync(InscripcionEventoModel inscripcion)
        {
            if (inscripcion == null || string.IsNullOrWhiteSpace(inscripcion.Cliente))
            {
                return;
            }
            string clave = ClavePersonas(inscripcion);
            if (!_personasPorContacto.TryGetValue(clave, out List<PersonaContactoEventoModel> personas))
            {
                try
                {
                    personas = await _servicio.LeerPersonasContacto(inscripcion.Empresa, inscripcion.Cliente, inscripcion.Contacto)
                        ?? new List<PersonaContactoEventoModel>();
                    _personasPorContacto[clave] = personas;
                }
                catch
                {
                    return;
                }
            }
            PonerPersonasDisponibles(inscripcion, personas);
        }

        private void PonerPersonasDisponibles(InscripcionEventoModel inscripcion, List<PersonaContactoEventoModel> personas)
        {
            _poniendoPersona = true;
            try
            {
                string elegida = inscripcion.NumeroPersonaAsiste;
                inscripcion.PersonasDisponibles = inscripcion.OpcionesPersona(personas);
                inscripcion.NumeroPersonaAsiste = elegida;
            }
            finally
            {
                _poniendoPersona = false;
            }
        }

        /// <summary>Mientras se rellena el combo desde aquí, el cambio no se guarda.</summary>
        private bool _poniendoPersona;

        private void Inscripcion_PropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (sender is not InscripcionEventoModel inscripcion)
            {
                return;
            }
            // Nesto#572: desplegar una tarjeta con «Ver detalle» la selecciona (los botones actúan sobre la que se ve abierta).
            if (e.PropertyName == nameof(InscripcionEventoModel.Desplegada))
            {
                if (inscripcion.Desplegada && inscripcion != InscripcionSeleccionada && Inscripciones.Contains(inscripcion))
                {
                    InscripcionSeleccionada = inscripcion;
                }
                return;
            }
            // Nesto#626: el combo presencial / online de la tarjeta se guarda al elegirlo
            if (e.PropertyName == nameof(InscripcionEventoModel.FormaAsistenciaEdicion))
            {
                if (!_poniendoFormaAsistencia)
                {
                    _ = CambiarFormaAsistenciaAsync(inscripcion);
                }
                return;
            }
            if (_poniendoPersona || e.PropertyName != nameof(InscripcionEventoModel.NumeroPersonaAsiste))
            {
                return;
            }
            _ = CambiarPersonaAsisteAsync(inscripcion);
        }

        /// <summary>
        /// Guarda la persona elegida en el combo «Asiste» (PUT api/Eventos/Inscripciones/{id}/PersonaContacto; «(sin indicar)»
        /// la quita). Si la API no la acepta, enseña su mensaje y el combo vuelve a la que había.
        /// </summary>
        public async Task CambiarPersonaAsisteAsync(InscripcionEventoModel inscripcion)
        {
            string nueva = inscripcion?.NumeroPersonaAsiste?.Trim() ?? string.Empty;
            string actual = inscripcion?.PersonaContacto?.Numero?.Trim() ?? string.Empty;
            if (inscripcion == null || nueva == actual)
            {
                return;
            }
            if (!TieneAcceso)
            {
                // Nesto#619: de consulta, el combo no se puede usar; si se llega aquí, se avisa y vuelve a la que había.
                _dialogService.ShowError(SIN_PERMISO_INSCRIPCION);
                _poniendoPersona = true;
                try
                {
                    inscripcion.NumeroPersonaAsiste = actual;
                }
                finally
                {
                    _poniendoPersona = false;
                }
                return;
            }
            try
            {
                EstaOcupado = true;
                InscripcionEventoModel guardada = await _servicio.CambiarPersonaContacto(inscripcion.Id, nueva);
                _poniendoPersona = true;
                try
                {
                    inscripcion.ActualizarPersona(guardada);
                }
                finally
                {
                    _poniendoPersona = false;
                }
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
                _poniendoPersona = true;
                try
                {
                    inscripcion.NumeroPersonaAsiste = actual;
                }
                finally
                {
                    _poniendoPersona = false;
                }
            }
            finally
            {
                EstaOcupado = false;
            }
        }

        /// <summary>El motivo de la facturación en Error, NoAutomatizable o SinCobro de la inscripción seleccionada.</summary>
        public string MensajeFacturacion => InscripcionSeleccionada?.Facturacion?.Mensaje;

        /// <summary>«8 inscritos: 2 reservadas, 5 pagadas, 1 asistió».</summary>
        public string ResumenInscripciones
        {
            get
            {
                List<InscripcionEventoModel> vivas = Inscripciones?
                    .Where(i => i.Estado != InscripcionEventoModel.CADUCADA && i.Estado != InscripcionEventoModel.ANULADA).ToList()
                    ?? new List<InscripcionEventoModel>();
                if (!vivas.Any())
                {
                    return "Sin inscritos.";
                }
                IEnumerable<string> partes = vivas.GroupBy(i => (i.EstadoTexto ?? i.Estado)?.ToLowerInvariant())
                    .Select(g => $"{g.Count()} {g.Key}");
                // Nesto#614: si alguna trae a más de una persona, cuántas personas son en total.
                int personas = vivas.Sum(i => i.NumeroAsistentes);
                string asistentes = personas != vivas.Count ? $" ({InscripcionEventoModel.TextoPersonas(personas)})" : string.Empty;
                // Nesto#619: cuántos son de los clientes del usuario (si tiene alguno)
                int mios = vivas.Count(i => i.EsDeMisClientes == true);
                string deSusClientes = mios > 0 ? $" De sus clientes: {mios}." : string.Empty;
                return $"{vivas.Count} inscritos{asistentes}: {string.Join(", ", partes)}.{deSusClientes}";
            }
        }

        private bool _cargandoInscripciones;

        public AsyncRelayCommand RecargarInscripcionesCommand { get; }

        public async Task CargarInscripcionesAsync()
        {
            EventoModel evento = Seleccionado;
            if (evento == null || evento.Id <= 0 || _cargandoInscripciones)
            {
                return;
            }
            try
            {
                _cargandoInscripciones = true;
                List<InscripcionEventoModel> lista = await _servicio.LeerInscripciones(evento.Id) ?? new List<InscripcionEventoModel>();
                if (Seleccionado?.Id != evento.Id)
                {
                    return; // Ha cambiado de evento mientras cargaba.
                }
                PonerInscripciones(lista);
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
            finally
            {
                _cargandoInscripciones = false;
            }
        }

        private void PonerInscripciones(IEnumerable<InscripcionEventoModel> lista)
        {
            int? anterior = InscripcionSeleccionada?.Id;
            foreach (InscripcionEventoModel vieja in Inscripciones ?? Enumerable.Empty<InscripcionEventoModel>())
            {
                vieja.PropertyChanged -= Inscripcion_PropertyChanged;
            }
            foreach (InscripcionEventoModel inscripcion in lista)
            {
                inscripcion.Asistio = inscripcion.Estado == InscripcionEventoModel.ASISTIO;
                if (_personasPorContacto.TryGetValue(ClavePersonas(inscripcion), out List<PersonaContactoEventoModel> personas))
                {
                    PonerPersonasDisponibles(inscripcion, personas);
                }
                inscripcion.PropertyChanged -= Inscripcion_PropertyChanged;
                inscripcion.PropertyChanged += Inscripcion_PropertyChanged;
            }
            Inscripciones = new ObservableCollection<InscripcionEventoModel>(lista);
            InscripcionSeleccionada = Inscripciones.FirstOrDefault(i => i.Id == anterior);
        }

        /// <summary>Sustituye en la lista la inscripción que devuelve la API (estado nuevo) sin recargar todo.</summary>
        private void Reemplazar(InscripcionEventoModel nueva)
        {
            if (nueva == null)
            {
                return;
            }
            List<InscripcionEventoModel> lista = Inscripciones.ToList();
            int posicion = lista.FindIndex(i => i.Id == nueva.Id);
            if (posicion >= 0)
            {
                lista[posicion] = nueva;
            }
            else
            {
                lista.Add(nueva);
            }
            InscripcionSeleccionada = null;
            PonerInscripciones(lista);
            InscripcionSeleccionada = Inscripciones.FirstOrDefault(i => i.Id == nueva.Id);
        }

        private void NotificarComandosInscripcion()
        {
            AnularInscripcionCommand.NotifyCanExecuteChanged();
            CambiarFormaPagoCommand.NotifyCanExecuteChanged();
            OnPropertyChanged(nameof(SePuedeCambiarFormaPagoSeleccionada));
            ConfirmaAsistenciaCommand.NotifyCanExecuteChanged();
            NoPodraIrCommand.NotifyCanExecuteChanged();
            MarcarPagadaCommand.NotifyCanExecuteChanged();
            FacturarCommand.NotifyCanExecuteChanged();
            CopiarEnlaceCommand.NotifyCanExecuteChanged();
            CopiarDatosTransferenciaCommand?.NotifyCanExecuteChanged();
            CambiarAsistentesCommand.NotifyCanExecuteChanged();
            PasarCursoACuponCommand?.NotifyCanExecuteChanged();
            OnPropertyChanged(nameof(VePasarCursoACupon));
        }

        public AsyncRelayCommand InscribirCommand { get; }

        /// <summary>Abre el diálogo de inscribir con el evento seleccionado; al volver, recarga los inscritos.</summary>
        public async Task InscribirAsync()
        {
            if (Seleccionado == null || Seleccionado.Id <= 0)
            {
                return;
            }
            try
            {
                ResultadoDialogo resultado = await _dialogService.ShowDialogAsync(InscribirEventoDialogViewModel.NOMBRE,
                    new ParametrosDialogo { { "eventoId", Seleccionado.Id } });
                if (resultado?.Result == ResultadoBoton.OK)
                {
                    await CargarInscripcionesAsync();
                }
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
        }

        public AsyncRelayCommand AnularInscripcionCommand { get; }

        public async Task AnularInscripcionAsync()
        {
            InscripcionEventoModel inscripcion = InscripcionSeleccionada;
            if (inscripcion == null || !inscripcion.SePuedeAnular)
            {
                return;
            }
            // Carlos 16/12/26: con un enlace de pago sin pagar, una segunda pregunta (Sí = la inscripción y el enlace; No = solo la
            // inscripción). Si el enlace lo comparten otras inscripciones (pedido de cursos), no se ofrece y se explica en la primera.
            if (!_dialogService.ShowConfirmationAnswer(TextosAnularInscripcion.TITULO, TextosAnularInscripcion.PreguntaAnular(inscripcion)))
            {
                return;
            }
            bool anularEnlace = inscripcion.TieneEnlacePendiente && !inscripcion.EnlaceCompartido
                && _dialogService.ShowConfirmationAnswer(TextosAnularInscripcion.TITULO_ENLACE, TextosAnularInscripcion.PreguntaEnlace(inscripcion));
            try
            {
                EstaOcupado = true;
                InscripcionEventoModel anulada = anularEnlace
                    ? await _servicio.AnularInscripcion(inscripcion.Id, true)
                    : await _servicio.AnularInscripcion(inscripcion.Id);
                Reemplazar(anulada);
                if (inscripcion.TieneEnlacePendiente)
                {
                    _dialogService.ShowNotification(TextosAnularInscripcion.TITULO, TextosAnularInscripcion.Resultado(inscripcion, anulada, anularEnlace));
                }
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
            finally
            {
                EstaOcupado = false;
            }
        }

        // ---------------- Sugerencia 1777: cambiar la forma de pago de una inscripción sin pagar ----------------

        /// <summary>Reservada y de pago; quien puede anularla (<see cref="SePuedeAnularSeleccionada"/>).</summary>
        public bool SePuedeCambiarFormaPagoSeleccionada => InscripcionSeleccionada?.SePuedeCambiarFormaPago == true && SePuedeAnularSeleccionada;

        public AsyncRelayCommand CambiarFormaPagoCommand { get; }

        /// <summary>Pide la forma nueva, confirma diciendo lo que va a pasar con su enlace, llama a la API, recarga y enseña sus avisos.</summary>
        public async Task CambiarFormaPagoAsync()
        {
            InscripcionEventoModel inscripcion = InscripcionSeleccionada;
            if (!SePuedeCambiarFormaPagoSeleccionada)
            {
                return;
            }
            if (inscripcion.TieneEnlacePendiente && inscripcion.EnlaceCompartido)
            {
                _dialogService.ShowError(TextosCambiarFormaPago.Compartido(inscripcion));
                return;
            }
            try
            {
                ResultadoDialogo resultado = await _dialogService.ShowDialogAsync(CambiarFormaPagoDialogViewModel.NOMBRE,
                    new ParametrosDialogo { { CambiarFormaPagoDialogViewModel.PARAMETRO_INSCRIPCION, inscripcion } });
                CambiarFormaPagoModel cambio = resultado?.Result == ResultadoBoton.OK
                    ? resultado.Parameters.GetValue<CambiarFormaPagoModel>(CambiarFormaPagoDialogViewModel.PARAMETRO_CAMBIO)
                    : null;
                if (cambio == null
                    || !_dialogService.ShowConfirmationAnswer(TextosCambiarFormaPago.TITULO, TextosCambiarFormaPago.Pregunta(inscripcion, cambio)))
                {
                    return;
                }
                EstaOcupado = true;
                AvisoEnlace = null;
                InscripcionEventoModel cambiada = await _servicio.CambiarFormaPago(inscripcion.Id, cambio);
                Reemplazar(cambiada);
                _dialogService.ShowNotification(TextosCambiarFormaPago.TITULO, TextosCambiarFormaPago.Resultado(cambiada));
                await CargarInscripcionesAsync();
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
            finally
            {
                EstaOcupado = false;
            }
        }

        // Marcar pagada a mano (Carlos, 14/10 y 15/10/26): la API no contabiliza nada. Desde el 19/11/26 solo Administración: lo normal
        // es cobrar la señal en Cajas.

        private string _formaPagoPago = MarcarPagoInscripcionModel.TRANSFERENCIA;
        public string FormaPagoPago { get => _formaPagoPago; set => SetProperty(ref _formaPagoPago, value); }

        private decimal? _importePago;
        /// <summary>Vacío = el importe de la señal del evento.</summary>
        public decimal? ImportePago { get => _importePago; set => SetProperty(ref _importePago, value); }

        private DateTime? _fechaPagoEdicion = DateTime.Today;
        public DateTime? FechaPagoEdicion { get => _fechaPagoEdicion; set => SetProperty(ref _fechaPagoEdicion, value); }

        public AsyncRelayCommand MarcarPagadaCommand { get; }

        public async Task MarcarPagadaAsync()
        {
            InscripcionEventoModel inscripcion = InscripcionSeleccionada;
            if (inscripcion == null || !inscripcion.SePuedeMarcarPagada)
            {
                return;
            }
            if (string.IsNullOrWhiteSpace(FormaPagoPago))
            {
                _dialogService.ShowError("Indique cómo ha pagado: Tarjeta, Transferencia o Efectivo.");
                return;
            }
            if (FechaPagoEdicion.HasValue && FechaPagoEdicion.Value.Date > DateTime.Today)
            {
                _dialogService.ShowError("La fecha del pago no puede ser futura.");
                return;
            }
            string aviso = " Esto NO contabiliza el cobro: la factura del curso quedará pendiente de cobro. Lo normal es cobrar la señal en Cajas.";
            if (!_dialogService.ShowConfirmationAnswer("Marcar como pagada",
                $"¿Marca como pagada ({FormaPagoPago.ToLowerInvariant()}, {(ImportePago ?? Seleccionado?.ImporteSenal ?? 0):C}) la inscripción de {inscripcion.Nombre?.Trim()} ({inscripcion.ClienteContacto})?{aviso}"))
            {
                return;
            }
            try
            {
                EstaOcupado = true;
                Reemplazar(await _servicio.MarcarPagada(inscripcion.Id, new MarcarPagoInscripcionModel
                {
                    FormaPago = FormaPagoPago,
                    Importe = ImportePago,
                    // Hoy = ahora (la API pone la hora); otro día, ese día.
                    Fecha = FechaPagoEdicion.HasValue && FechaPagoEdicion.Value.Date != DateTime.Today ? FechaPagoEdicion.Value.Date : null
                }));
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
            finally
            {
                EstaOcupado = false;
            }
        }

        public AsyncRelayCommand ConfirmaAsistenciaCommand { get; }
        public AsyncRelayCommand NoPodraIrCommand { get; }

        /// <summary>NestoAPI#690: la tienda apunta lo que le ha dicho el cliente («Confirma» o «No podrá ir»; no anula nada).</summary>
        public async Task ConfirmarAsistenciaAsync(string respuesta)
        {
            InscripcionEventoModel inscripcion = InscripcionSeleccionada;
            if (inscripcion == null || !inscripcion.SePuedeConfirmarAsistencia)
            {
                return;
            }
            try
            {
                EstaOcupado = true;
                Reemplazar(await _servicio.ConfirmarAsistencia(inscripcion.Id, respuesta));
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
            finally
            {
                EstaOcupado = false;
            }
        }

        // ---------------- Nesto#614 (NestoAPI#811): cuántas personas vienen con la inscripción ----------------

        public AsyncRelayCommand<InscripcionEventoModel> CambiarAsistentesCommand { get; }

        /// <summary>
        /// Guarda el número de asistentes escrito en la ficha (PUT api/Eventos/Inscripciones/{id}/Asistentes). Si la API no lo
        /// acepta (no caben, no ha comprado tantas unidades…), enseña su mensaje tal cual y vuelve al número que tenía. Si va
        /// bien, recarga los eventos para que las plazas ocupadas (que suma la API) estén al día, y enseña los avisos.
        /// </summary>
        public async Task CambiarAsistentesAsync(InscripcionEventoModel inscripcion)
        {
            if (inscripcion == null || !inscripcion.SePuedenCambiarAsistentes)
            {
                return;
            }
            int nuevos = inscripcion.AsistentesEdicion ?? 0;
            if (nuevos < 1)
            {
                _dialogService.ShowError("El número de asistentes tiene que ser al menos 1.");
                inscripcion.AsistentesEdicion = null;
                return;
            }
            if (nuevos == inscripcion.NumeroAsistentes)
            {
                return;
            }
            InscripcionEventoModel guardada;
            try
            {
                EstaOcupado = true;
                guardada = await _servicio.CambiarAsistentes(inscripcion.Id, nuevos);
            }
            catch (Exception ex)
            {
                inscripcion.AsistentesEdicion = null;
                _dialogService.ShowError(ex.Message);
                return;
            }
            finally
            {
                EstaOcupado = false;
            }
            Reemplazar(guardada);
            await CargarAsync(); // Las plazas ocupadas del evento (la API suma los asistentes)
            List<string> avisos = guardada?.Avisos?.Where(a => !string.IsNullOrWhiteSpace(a)).Select(a => a.Trim()).ToList();
            if (avisos != null && avisos.Any())
            {
                _dialogService.ShowNotification("Asistentes", string.Join(Environment.NewLine, avisos));
            }
        }

        public AsyncRelayCommand FacturarCommand { get; }

        /// <summary>NestoAPI#612: relanza la facturación del curso (pedido, factura exenta, liquidación) desde donde se quedó.</summary>
        public async Task FacturarAsync()
        {
            InscripcionEventoModel inscripcion = InscripcionSeleccionada;
            if (inscripcion == null || !inscripcion.SePuedeFacturar)
            {
                return;
            }
            try
            {
                EstaOcupado = true;
                InscripcionEventoModel facturada = await _servicio.FacturarCurso(inscripcion.Id);
                Reemplazar(facturada);
                if (!string.IsNullOrWhiteSpace(facturada?.Facturacion?.Factura))
                {
                    _dialogService.ShowNotification("Curso facturado", $"El curso de {facturada.Nombre?.Trim()} está en la factura {facturada.Facturacion.Factura.Trim()}.");
                }
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
            finally
            {
                EstaOcupado = false;
            }
        }

        // Lista de asistencia: desde el día del evento; las pagadas marcadas pasan a Asistió y el resto a No asistió (pierden el cupón).

        /// <summary>Nesto#619: quien mantiene eventos y con la lista entera (con «Solo mis clientes», los ocultos se quedarían sin marcar).</summary>
        public bool SePuedePasarLista => TieneAcceso && SeOfreceListaAsistencia && !FiltroMisClientesActivo && Seleccionado != null
            && Seleccionado.Fecha.Date <= DateTime.Today
            && (Inscripciones?.Any(i => i.EntraEnListaAsistencia) ?? false);

        /// <summary>
        /// NestoAPI#908: en un evento online no se pasa lista (ni casilla «Vino» ni «Guardar lista»): la API da por asistidas
        /// a las pagadas. Sin el dato (API de antes), true.
        /// </summary>
        public bool SeOfreceListaAsistencia => Seleccionado?.SePasaLista != false;

        /// <summary>La casilla «Vino» de cada inscrito: quien mantiene eventos y en un evento en el que se pasa lista.</summary>
        public bool VeCasillaAsistencia => TieneAcceso && SeOfreceListaAsistencia;

        public string AvisoListaAsistencia
        {
            get
            {
                if (Seleccionado == null)
                {
                    return string.Empty;
                }
                if (!SeOfreceListaAsistencia)
                {
                    return string.IsNullOrWhiteSpace(Seleccionado.TextoListaAsistencia)
                        ? "Evento online: no se pasa lista."
                        : Seleccionado.TextoListaAsistencia.Trim();
                }
                if (!TieneAcceso)
                {
                    return "La lista de asistencia la pasan la tienda del evento, Administración y Dirección.";
                }
                if (FiltroMisClientesActivo)
                {
                    return "Quite «Solo mis clientes» para pasar lista: se pasa con todos los inscritos.";
                }
                if (Seleccionado.Fecha.Date > DateTime.Today)
                {
                    return $"La lista se pasa desde el día del evento ({Seleccionado.Fecha:dd/MM/yyyy}).";
                }
                string pasada = Seleccionado.FechaListaAsistencia.HasValue
                    ? $"Lista pasada el {Seleccionado.FechaListaAsistencia.Value:dd/MM/yyyy HH:mm}; se puede corregir. "
                    : string.Empty;
                return pasada + "Marque quién ha venido: los que no marque pasan a «No asistió» y pierden el cupón.";
            }
        }

        public AsyncRelayCommand GuardarAsistenciaCommand { get; }

        /// <summary>
        /// «Las siguientes personas pagaron y no están marcadas: Ana P., Lucía R. Quedarán como ‘No asistió’ y perderán su
        /// cupón. ¿Desea guardar la lista?»; null si todas las que pagaron están marcadas (las gratuitas no cuentan).
        /// </summary>
        public static string MensajePagadasSinMarcar(IEnumerable<InscripcionEventoModel> enLista)
        {
            List<string> nombres = enLista?
                .Where(i => i.EntraEnListaAsistencia && !i.EsGratuita && !i.Asistio)
                .Select(i => string.IsNullOrWhiteSpace(i.Nombre) ? i.ClienteContacto : i.Nombre.Trim())
                .ToList() ?? new List<string>();
            if (!nombres.Any())
            {
                return null;
            }
            string lista = string.Join(", ", nombres);
            return $"Las siguientes personas pagaron y no están marcadas: {lista}{(lista.EndsWith(".") ? string.Empty : ".")} Quedarán como ‘No asistió’ y perderán su cupón. ¿Desea guardar la lista?";
        }

        public async Task GuardarAsistenciaAsync()
        {
            EventoModel evento = Seleccionado;
            if (evento == null || !SePuedePasarLista)
            {
                return;
            }
            List<InscripcionEventoModel> enLista = Inscripciones.Where(i => i.EntraEnListaAsistencia).ToList();
            List<int> asistentes = enLista.Where(i => i.Asistio).Select(i => i.Id).ToList();
            // Carlos 22/10/26: solo se pregunta si alguien que pagó se queda sin marcar (con sus nombres y «No» por defecto);
            // si no, se guarda sin preguntar.
            string mensaje = MensajePagadasSinMarcar(enLista);
            if (mensaje != null && !_dialogService.ShowConfirmationAnswer("Lista de asistencia", mensaje, porDefectoNo: true))
            {
                return;
            }
            // NestoAPI#908: si ya ha dicho que sí a dejar sin marcar a todas las que pagaron, no se le vuelve a preguntar lo mismo
            bool yaConfirmoNadieMarcado = mensaje != null && asistentes.Count == 0;
            try
            {
                EstaOcupado = true;
                List<InscripcionEventoModel> resultado;
                try
                {
                    resultado = await _servicio.PasarLista(evento.Id, asistentes);
                }
                catch (ListaSinAsistentesException pregunta)
                {
                    // NestoAPI#908: 409 LISTA_SIN_ASISTENTES: nadie marcado; con un «sí» expreso se reenvía con Confirmar
                    if (!yaConfirmoNadieMarcado && !_dialogService.ShowConfirmationAnswer("Lista de asistencia", pregunta.Message, porDefectoNo: true))
                    {
                        return;
                    }
                    resultado = await _servicio.PasarLista(evento.Id, asistentes, true);
                }
                await CargarAsync(); // FechaListaAsistencia del evento y los inscritos al día
                _dialogService.ShowNotification("Lista de asistencia", $"Guardada la lista de «{evento.Titulo}» ({resultado?.Count ?? 0} inscritos en la lista).");
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
            finally
            {
                EstaOcupado = false;
            }
        }
    }
}

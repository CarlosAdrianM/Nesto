using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nesto.Modulos.Buscador.Models;
using Nesto.Modulos.Buscador.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;

namespace Nesto.Modulos.Buscador.ViewModels
{
    /// <summary>Una opción de un filtro (valor para la API y texto para la pantalla).</summary>
    public sealed class OpcionFiltro
    {
        public OpcionFiltro(string valor, string texto)
        {
            Valor = valor;
            Texto = texto;
        }

        public string Valor { get; }
        public string Texto { get; }
        public override string ToString() => Texto;
    }

    /// <summary>Una fila de la lista de propuestas (izquierda).</summary>
    public class PropuestaFilaViewModel
    {
        public PropuestaFilaViewModel(PropuestaCriterioModel modelo)
        {
            Modelo = modelo ?? new PropuestaCriterioModel();
        }

        public PropuestaCriterioModel Modelo { get; }
        public int Id => Modelo.Propuesta;
        public string Pregunta => Modelo.Pregunta?.Trim() ?? string.Empty;
        public string Estado => Modelo.Estado;
        public string TextoEstado => ReglasGestionAsesor.TextoEstado(Modelo.Estado);
        public bool Seguridad => Modelo.Seguridad;
        public bool EnVotacion => Modelo.Estado == EstadosPropuesta.EN_VOTACION;
        public bool Aceptada => Modelo.Estado == EstadosPropuesta.ACEPTADA;
        public bool Rechazada => Modelo.Estado == EstadosPropuesta.RECHAZADA;
        public bool SinRedactar => Modelo.Estado == EstadosPropuesta.SIN_REDACTAR;
        public string TextoTipo => ReglasGestionAsesor.TextoTipoAportacion(Modelo.Tipo);
        public string TextoVotos => ReglasGestionAsesor.TextoRecuento(Modelo.Si, Modelo.No, Modelo.NoSe);
        public string TextoFaltan => ReglasGestionAsesor.TextoFaltan(Modelo.FaltanParaDecidir, Modelo.SoloDirectoraTecnica, Modelo.Estado);
        public string TextoAutores => ReglasGestionAsesor.Enumerar((Modelo.Autores ?? new List<string>())
            .Where(a => !string.IsNullOrWhiteSpace(a)).Select(a => a.Trim()).Distinct(StringComparer.OrdinalIgnoreCase));
        public string TextoFecha => Modelo.Fecha.HasValue ? Modelo.Fecha.Value.ToString("dd/MM HH:mm") : string.Empty;
        public string TextoPropuesta => Modelo.Criterio?.Texto?.Trim() ?? string.Empty;
    }

    /// <summary>Lo que aportó un autor o coautor, en el detalle.</summary>
    public class AportacionFilaViewModel
    {
        public AportacionFilaViewModel(AportacionPropuestaModel autor)
        {
            Nombre = autor?.Usuario?.Trim() ?? string.Empty;
            Tipo = ReglasGestionAsesor.TextoTipoAportacion(autor?.Tipo);
            EsDano = autor?.Tipo == "Dano";
            string producto = ReglasGestionAsesor.TextoProducto(new ProductoCriterioModel { Producto = autor?.Producto, Nombre = autor?.NombreProducto });
            Texto = string.Join(" · ", new[] { producto, autor?.Texto?.Trim() }.Where(t => !string.IsNullOrWhiteSpace(t)));
        }

        public string Nombre { get; }
        public string Tipo { get; }
        public bool EsDano { get; }
        public string Texto { get; }
    }

    /// <summary>Un voto en el detalle.</summary>
    public class VotoFilaViewModel
    {
        public VotoFilaViewModel(VotoPropuestaModel voto)
        {
            Nombre = voto?.Usuario?.Trim() ?? string.Empty;
            Voto = ReglasGestionAsesor.TextoVoto(voto?.Voto);
            EsSi = voto?.Voto == VotosValidacion.SI;
            EsNo = voto?.Voto == VotosValidacion.NO;
            Motivo = voto?.Motivo?.Trim() ?? string.Empty;
            DirectoraTecnica = voto?.EsDirectoraTecnica == true;
            FiabilidadVotanteModel f = voto?.Fiabilidad;
            TextoFiabilidad = f == null ? string.Empty : ReglasGestionAsesor.TextoFiabilidad(f.Contestadas, f.Aciertos, f.Cuenta);
            NoCuenta = f != null && !f.Cuenta && !DirectoraTecnica;
        }

        /// <summary>«Fiable: 6 de 7 de control» o «NO CUENTA: …» (solo supervisión; quien vota nunca lo ve).</summary>
        public string TextoFiabilidad { get; }
        public bool NoCuenta { get; }

        public string Nombre { get; }
        public string Voto { get; }
        public bool EsSi { get; }
        public bool EsNo { get; }
        public string Motivo { get; }
        /// <summary>«— el motivo» o vacío.</summary>
        public string TextoMotivo => string.IsNullOrEmpty(Motivo) ? string.Empty : "— " + Motivo;
        public bool DirectoraTecnica { get; }
        public string TextoDirectoraTecnica => DirectoraTecnica ? "(directora técnica)" : string.Empty;
    }

    /// <summary>Un producto del editor del criterio, con su sentido y para quitarlo.</summary>
    public class ProductoEditableViewModel : ObservableObject
    {
        private bool _evitar;

        public ProductoEditableViewModel(ProductoCriterioModel producto)
        {
            Producto = producto?.Producto?.Trim() ?? string.Empty;
            Nombre = producto?.Nombre?.Trim();
            _evitar = ReglasGestionAsesor.EsEvitar(producto?.Sentido);
        }

        public string Producto { get; }
        public string Nombre { get; }
        public string Texto => ReglasGestionAsesor.TextoProducto(new ProductoCriterioModel { Producto = Producto, Nombre = Nombre });

        /// <summary>Marcado = evitar; sin marcar = recomendar.</summary>
        public bool Evitar
        {
            get => _evitar;
            set
            {
                if (SetProperty(ref _evitar, value))
                {
                    OnPropertyChanged(nameof(TextoSentido));
                }
            }
        }

        public string TextoSentido => _evitar ? "Evitar" : "Recomendar";

        public ProductoCriterioModel AModelo() => new ProductoCriterioModel
        {
            Producto = Producto,
            Nombre = Nombre,
            Sentido = _evitar ? SentidosCriterio.EVITAR : SentidosCriterio.RECOMENDAR
        };
    }

    /// <summary>
    /// Pestaña «Propuestas»: SUPERVISIÓN. A la izquierda la lista (filtro por estado; las de seguridad destacadas); a la derecha el
    /// detalle: la pregunta, lo que contestó el asesor, quién lo aportó, quién votó qué y el criterio redactado. Excepciones, con motivo
    /// y rastro en la API: forzar aceptar (con «Ver qué pasaría» antes) o rechazar, corregir el texto, volver a redactar. Y «Probar la
    /// pregunta otra vez» con antes y después lado a lado.
    /// </summary>
    public class PropuestasGestionViewModel : PestanaGestionViewModel
    {
        public const int TAMANO_PAGINA = 50;

        private readonly IServicioGestionAsesor _servicio;
        private OpcionFiltro _filtro;
        private bool _soloSeguridad;
        private PropuestaFilaViewModel _seleccionada;
        private BandejaPropuestasModel _bandeja;
        private int _pagina = 1;
        private string _editorPregunta;
        private string _editorTexto;
        private bool _editorSeguridad;
        private string _nuevaReferencia;
        private string _motivo;
        private bool _trabajando;
        private string _errorDetalle;
        private string _resultadoAccion;
        private bool _probando;
        private IReadOnlyList<string> _antes;
        private IReadOnlyList<string> _ahora;
        private string _textoCambia;

        public PropuestasGestionViewModel(IServicioGestionAsesor servicio, Action<AsesorApiException> anotar) : base(anotar)
        {
            _servicio = servicio ?? throw new ArgumentNullException(nameof(servicio));
            Filtros = new List<OpcionFiltro>
            {
                new OpcionFiltro(EstadosPropuesta.TODAS, "Todas"),
                new OpcionFiltro(EstadosPropuesta.EN_VOTACION, "En votación"),
                new OpcionFiltro(EstadosPropuesta.SIN_REDACTAR, "Sin redactar"),
                new OpcionFiltro(EstadosPropuesta.ACEPTADA, "Aceptadas"),
                new OpcionFiltro(EstadosPropuesta.RECHAZADA, "Rechazadas")
            };
            _filtro = Filtros[0];
            VerMasCommand = new AsyncRelayCommand(VerMasAsync, () => HayMas);
            EnsayoAceptarCommand = new AsyncRelayCommand(() => ForzarAsync(aceptar: true, ensayo: true), () => PuedeAceptar && HayMotivo);
            ForzarAceptarCommand = new AsyncRelayCommand(() => ForzarAsync(aceptar: true, ensayo: false), () => PuedeAceptar && HayMotivo);
            ForzarRechazarCommand = new AsyncRelayCommand(() => ForzarAsync(aceptar: false, ensayo: false), () => PuedeRechazar && HayMotivo);
            GuardarTextoCommand = new AsyncRelayCommand(GuardarTextoAsync,
                () => PuedeCorregirCriterio && !_trabajando && HayMotivo && !string.IsNullOrWhiteSpace(_editorTexto));
            RedactarCommand = new AsyncRelayCommand(RedactarAsync, () => HaySeleccion && !_trabajando && PuedeRedactar);
            ProbarCommand = new AsyncRelayCommand(ProbarAsync, () => HaySeleccion && !_probando && _seleccionada.Modelo.Mensaje > 0);
            AnadirProductoCommand = new RelayCommand(AnadirProducto, () => HaySeleccion && !string.IsNullOrWhiteSpace(_nuevaReferencia));
            QuitarProductoCommand = new RelayCommand<ProductoEditableViewModel>(p => { if (p != null) { _ = EditorProductos.Remove(p); } });
        }

        public IReadOnlyList<OpcionFiltro> Filtros { get; }

        public OpcionFiltro Filtro
        {
            get => _filtro;
            set
            {
                if (value != null && SetProperty(ref _filtro, value))
                {
                    _ = CargarAsync();
                }
            }
        }

        /// <summary>Solo las de seguridad (las que decide la directora técnica).</summary>
        public bool SoloSeguridad
        {
            get => _soloSeguridad;
            set
            {
                if (SetProperty(ref _soloSeguridad, value))
                {
                    _ = CargarAsync();
                }
            }
        }

        public ObservableCollection<PropuestaFilaViewModel> Filas { get; } = new ObservableCollection<PropuestaFilaViewModel>();

        public bool SinFilas => Cargada && Filas.Count == 0 && string.IsNullOrEmpty(Error);

        /// <summary>«23 propuestas en 90 días · 9 en votación · 1 sin redactar · 2 de seguridad».</summary>
        public string TextoRecuento => _bandeja == null ? string.Empty
            : $"{_bandeja.Total} en 90 días · {_bandeja.EnVotacion} en votación · {_bandeja.SinRedactar} sin redactar · {_bandeja.Seguridad} de seguridad";

        public bool HayMas => _bandeja != null && Filas.Count < _bandeja.Total;

        public IAsyncRelayCommand VerMasCommand { get; }

        public override async Task CargarAsync()
        {
            _pagina = 1;
            int? seleccionada = _seleccionada?.Id;
            await LeerPaginaAsync(limpiar: true);
            Seleccionada = Filas.FirstOrDefault(f => f.Id == seleccionada) ?? Filas.FirstOrDefault();
        }

        private async Task VerMasAsync()
        {
            _pagina++;
            await LeerPaginaAsync(limpiar: false);
        }

        private async Task LeerPaginaAsync(bool limpiar)
        {
            Cargando = true;
            Error = null;
            try
            {
                BandejaPropuestasModel bandeja = await _servicio.Propuestas(_filtro?.Valor, _soloSeguridad, _pagina, TAMANO_PAGINA);
                _bandeja = bandeja ?? new BandejaPropuestasModel();
                if (limpiar)
                {
                    Filas.Clear();
                }
                foreach (PropuestaCriterioModel propuesta in _bandeja.Filas ?? new List<PropuestaCriterioModel>())
                {
                    if (propuesta != null && Filas.All(f => f.Id != propuesta.Propuesta))
                    {
                        Filas.Add(new PropuestaFilaViewModel(propuesta));
                    }
                }
            }
            catch (AsesorApiException ex)
            {
                if (limpiar)
                {
                    Filas.Clear();
                    _bandeja = null;
                }
                Fallo(ex);
            }
            finally
            {
                Cargando = false;
                Cargada = true;
                OnPropertyChanged(nameof(TextoRecuento));
                OnPropertyChanged(nameof(HayMas));
                OnPropertyChanged(nameof(SinFilas));
                VerMasCommand.NotifyCanExecuteChanged();
            }
        }

        #region Detalle

        public PropuestaFilaViewModel Seleccionada
        {
            get => _seleccionada;
            set
            {
                if (SetProperty(ref _seleccionada, value))
                {
                    LlenarDetalle();
                }
            }
        }

        public bool HaySeleccion => _seleccionada != null;

        public bool EsAceptada => _seleccionada?.Aceptada == true;
        public bool EsRechazada => _seleccionada?.Rechazada == true;
        public bool EsSinRedactar => _seleccionada?.SinRedactar == true;
        public bool EsEnVotacion => _seleccionada?.EnVotacion == true;

        /// <summary>Se puede volver a redactar: sin redactar o en votación.</summary>
        public bool PuedeRedactar => EsSinRedactar || EsEnVotacion;

        /// <summary>Corregir el texto de un criterio ya aceptado (PUT …/Criterios/{clave}).</summary>
        public bool PuedeCorregirCriterio => EsAceptada && !string.IsNullOrWhiteSpace(_seleccionada?.Modelo.CriterioClave);

        public string Pregunta => _seleccionada?.Pregunta ?? string.Empty;

        /// <summary>Lo anterior de la charla si la pregunta era una continuación.</summary>
        public string AntesCharla => _seleccionada?.Modelo.Antes?.Trim() ?? string.Empty;

        /// <summary>«Preguntó usuario1 el 18/12 a las 10:31 · mensaje 128».</summary>
        public string TextoMensaje
        {
            get
            {
                PropuestaCriterioModel m = _seleccionada?.Modelo;
                if (m == null)
                {
                    return string.Empty;
                }
                string quien = string.IsNullOrWhiteSpace(m.PreguntadoPor) ? "Preguntado" : "Preguntó " + m.PreguntadoPor.Trim();
                string cuando = m.FechaMensaje.HasValue ? m.FechaMensaje.Value.ToString(" 'el' dd/MM 'a las' HH:mm") : string.Empty;
                return $"{quien}{cuando} · mensaje {m.Mensaje}";
            }
        }

        public string TextoFaltan => _seleccionada?.TextoFaltan ?? string.Empty;
        public string TextoTipo => _seleccionada?.TextoTipo ?? string.Empty;

        /// <summary>Por qué sigue sin redactar (el último error del job) y cuántas veces se ha intentado.</summary>
        public string TextoSinRedactar
        {
            get
            {
                PropuestaCriterioModel m = _seleccionada?.Modelo;
                if (m == null || !EsSinRedactar)
                {
                    return string.Empty;
                }
                string error = string.IsNullOrWhiteSpace(m.UltimoError) ? "Todavía sin texto." : m.UltimoError.Trim();
                return m.Intentos > 0 ? $"{error} (intentos: {m.Intentos}; se reintenta sola)" : error + " Se reintenta sola.";
            }
        }
        public string RespuestaResumen => _seleccionada?.Modelo.RespuestaResumen?.Trim() ?? string.Empty;
        public string TextoEstado => _seleccionada?.TextoEstado ?? string.Empty;
        public string TextoVotos => _seleccionada?.TextoVotos ?? string.Empty;

        /// <summary>«Aceptada por votos el 18/12 a las 10:30 · criterio J12» o por qué sigue sin redactar.</summary>
        public string TextoDecision
        {
            get
            {
                PropuestaCriterioModel m = _seleccionada?.Modelo;
                if (m == null)
                {
                    return string.Empty;
                }
                var partes = new List<string>();
                if (!string.IsNullOrWhiteSpace(m.DecididaPor))
                {
                    partes.Add(ReglasGestionAsesor.TextoEstado(m.Estado) + " " + ReglasGestionAsesor.TextoDecididaPor(m.DecididaPor)
                        + (m.Decidida.HasValue ? m.Decidida.Value.ToString(" 'el' dd/MM 'a las' HH:mm") : string.Empty));
                }
                if (!string.IsNullOrWhiteSpace(m.MotivoDecision))
                {
                    partes.Add("«" + m.MotivoDecision.Trim() + "»");
                }
                if (!string.IsNullOrWhiteSpace(m.CriterioClave))
                {
                    partes.Add("criterio " + m.CriterioClave.Trim() + (m.CriterioActivo == false ? " (desactivado)" : string.Empty));
                }
                return string.Join(" · ", partes);
            }
        }

        public bool Seguridad => _seleccionada?.Seguridad == true;

        public ObservableCollection<AportacionFilaViewModel> Aportaciones { get; } = new ObservableCollection<AportacionFilaViewModel>();

        /// <summary>El aviso que redactó el modelo con el criterio, si lo hay.</summary>
        public string AvisoCriterio => _seleccionada?.Modelo.Criterio?.Aviso?.Trim() ?? string.Empty;
        public ObservableCollection<VotoFilaViewModel> Votos { get; } = new ObservableCollection<VotoFilaViewModel>();
        public bool SinVotos => HaySeleccion && Votos.Count == 0;

        public string EditorPregunta
        {
            get => _editorPregunta;
            set => SetProperty(ref _editorPregunta, value);
        }

        public string EditorTexto
        {
            get => _editorTexto;
            set
            {
                if (SetProperty(ref _editorTexto, value))
                {
                    NotificarAcciones();
                }
            }
        }

        public bool EditorSeguridad
        {
            get => _editorSeguridad;
            set => SetProperty(ref _editorSeguridad, value);
        }

        public ObservableCollection<ProductoEditableViewModel> EditorProductos { get; } = new ObservableCollection<ProductoEditableViewModel>();

        /// <summary>La referencia para añadir un producto al criterio.</summary>
        public string NuevaReferencia
        {
            get => _nuevaReferencia;
            set
            {
                if (SetProperty(ref _nuevaReferencia, value))
                {
                    AnadirProductoCommand.NotifyCanExecuteChanged();
                }
            }
        }

        /// <summary>El motivo de la excepción (obligatorio para forzar o corregir: queda en el rastro).</summary>
        public string Motivo
        {
            get => _motivo;
            set
            {
                if (SetProperty(ref _motivo, value))
                {
                    NotificarAcciones();
                }
            }
        }

        public bool HayMotivo => !string.IsNullOrWhiteSpace(_motivo);

        public bool Trabajando
        {
            get => _trabajando;
            private set
            {
                if (SetProperty(ref _trabajando, value))
                {
                    NotificarAcciones();
                }
            }
        }

        /// <summary>Aceptar a la fuerza: si no lo está ya y hay texto (el corregido va con ella).</summary>
        public bool PuedeAceptar => HaySeleccion && !_trabajando && !EsAceptada && !string.IsNullOrWhiteSpace(_editorTexto);

        /// <summary>Rechazar a la fuerza: si no lo está ya (una aceptada se rechaza y su criterio se desactiva).</summary>
        public bool PuedeRechazar => HaySeleccion && !_trabajando && !EsRechazada;

        public string ErrorDetalle
        {
            get => _errorDetalle;
            private set => SetProperty(ref _errorDetalle, value);
        }

        public string ResultadoAccion
        {
            get => _resultadoAccion;
            private set => SetProperty(ref _resultadoAccion, value);
        }

        public IAsyncRelayCommand EnsayoAceptarCommand { get; }
        public IAsyncRelayCommand ForzarAceptarCommand { get; }
        public IAsyncRelayCommand ForzarRechazarCommand { get; }
        public IAsyncRelayCommand GuardarTextoCommand { get; }
        public IAsyncRelayCommand RedactarCommand { get; }
        public IAsyncRelayCommand ProbarCommand { get; }
        public IRelayCommand AnadirProductoCommand { get; }
        public IRelayCommand<ProductoEditableViewModel> QuitarProductoCommand { get; }

        private void LlenarDetalle()
        {
            Aportaciones.Clear();
            Votos.Clear();
            EditorProductos.Clear();
            PropuestaCriterioModel m = _seleccionada?.Modelo;
            foreach (AportacionPropuestaModel aportacion in m?.Aportaciones ?? new List<AportacionPropuestaModel>())
            {
                Aportaciones.Add(new AportacionFilaViewModel(aportacion));
            }
            foreach (VotoPropuestaModel voto in m?.Votos ?? new List<VotoPropuestaModel>())
            {
                Votos.Add(new VotoFilaViewModel(voto));
            }
            CriterioNuevoModel criterio = m?.Criterio;
            _editorPregunta = criterio?.Pregunta ?? m?.Pregunta;
            _editorTexto = criterio?.Texto;
            _editorSeguridad = criterio?.Seguridad ?? m?.Seguridad ?? false;
            foreach (ProductoCriterioModel producto in criterio?.Productos ?? new List<ProductoCriterioModel>())
            {
                EditorProductos.Add(new ProductoEditableViewModel(producto));
            }
            _motivo = null;
            _nuevaReferencia = null;
            ErrorDetalle = null;
            ResultadoAccion = null;
            Antes = null;
            Ahora = null;
            TextoCambia = null;
            foreach (string propiedad in new[]
            {
                nameof(HaySeleccion), nameof(EsAceptada), nameof(EsRechazada), nameof(EsSinRedactar), nameof(EsEnVotacion), nameof(PuedeRedactar),
                nameof(PuedeCorregirCriterio), nameof(AntesCharla), nameof(TextoMensaje), nameof(TextoFaltan), nameof(TextoTipo), nameof(TextoSinRedactar),
                nameof(AvisoCriterio), nameof(Pregunta), nameof(RespuestaResumen),
                nameof(TextoEstado), nameof(TextoVotos), nameof(TextoDecision), nameof(Seguridad), nameof(SinVotos), nameof(EditorPregunta),
                nameof(EditorTexto), nameof(EditorSeguridad), nameof(Motivo), nameof(HayMotivo), nameof(NuevaReferencia)
            })
            {
                OnPropertyChanged(propiedad);
            }
            NotificarAcciones();
        }

        private CriterioNuevoModel CriterioDelEditor()
            => ReglasGestionAsesor.CriterioParaGuardar(_editorPregunta, _editorTexto, EditorProductos.Select(p => p.AModelo()), _editorSeguridad);

        /// <summary>Si el editor dice lo mismo que lo redactado (entonces no se manda el criterio al forzar).</summary>
        private bool EditorSinCambios()
        {
            CriterioNuevoModel original = _seleccionada?.Modelo.Criterio;
            CriterioNuevoModel editado = CriterioDelEditor();
            if (original == null || editado == null)
            {
                return false;
            }
            CriterioNuevoModel limpio = ReglasGestionAsesor.CriterioParaGuardar(original.Pregunta, original.Texto, original.Productos, original.Seguridad);
            return limpio != null
                && string.Equals(limpio.Pregunta, editado.Pregunta, StringComparison.Ordinal)
                && string.Equals(limpio.Texto, editado.Texto, StringComparison.Ordinal)
                && limpio.Seguridad == editado.Seguridad
                && limpio.Productos.Select(p => p.Producto + "|" + p.Sentido).SequenceEqual(editado.Productos.Select(p => p.Producto + "|" + p.Sentido));
        }

        /// <summary>Aceptar (o «Ver qué pasaría») o rechazar como excepción. Con el criterio corregido solo si se ha tocado.</summary>
        public async Task ForzarAsync(bool aceptar, bool ensayo)
        {
            PropuestaFilaViewModel fila = _seleccionada;
            if (fila == null || _trabajando)
            {
                return;
            }
            Trabajando = true;
            ErrorDetalle = null;
            ResultadoAccion = null;
            try
            {
                var forzar = new ForzarPropuestaModel
                {
                    Decision = aceptar ? ForzarPropuestaModel.ACEPTAR : ForzarPropuestaModel.RECHAZAR,
                    Motivo = string.IsNullOrWhiteSpace(_motivo) ? null : _motivo.Trim(),
                    Criterio = aceptar && !EditorSinCambios() ? CriterioDelEditor() : null,
                    Ensayo = ensayo
                };
                RespuestaForzarModel respuesta = await _servicio.Forzar(fila.Id, forzar);
                string texto = ReglasGestionAsesor.TextoResultadoForzar(respuesta ?? new RespuestaForzarModel(), aceptar, ensayo);
                if (!ensayo)
                {
                    await CargarAsync();
                }
                ResultadoAccion = texto;
            }
            catch (AsesorApiException ex)
            {
                await FalloDetalle(ex);
            }
            finally
            {
                Trabajando = false;
            }
        }

        /// <summary>Corregir el texto de un criterio YA ACEPTADO (PUT …/Criterios/{clave}). Motivo obligatorio.</summary>
        public async Task GuardarTextoAsync()
        {
            PropuestaFilaViewModel fila = _seleccionada;
            CriterioNuevoModel criterio = CriterioDelEditor();
            if (fila == null || criterio == null || _trabajando || !PuedeCorregirCriterio)
            {
                return;
            }
            Trabajando = true;
            ErrorDetalle = null;
            ResultadoAccion = null;
            try
            {
                string clave = fila.Modelo.CriterioClave.Trim();
                RespuestaCorregirCriterioModel respuesta = await _servicio.CorregirCriterio(clave, new CorregirCriterioModel
                {
                    Pregunta = criterio.Pregunta,
                    Texto = criterio.Texto,
                    Productos = criterio.Productos,
                    Seguridad = criterio.Seguridad,
                    Motivo = _motivo?.Trim()
                });
                await CargarAsync();
                var lineas = new List<string> { $"Criterio {clave} corregido: el asesor ya usa el texto nuevo." };
                if (respuesta != null && !respuesta.VectorCalculado)
                {
                    lineas.Add("Entrará en la búsqueda en cuanto se calcule su vector (se reintenta solo).");
                }
                lineas.AddRange((respuesta?.Avisos ?? new List<string>()).Where(a => !string.IsNullOrWhiteSpace(a)).Select(a => a.Trim()));
                ResultadoAccion = string.Join(Environment.NewLine, lineas);
            }
            catch (AsesorApiException ex)
            {
                await FalloDetalle(ex);
            }
            finally
            {
                Trabajando = false;
            }
        }

        /// <summary>
        /// «Volver a redactar» con el modelo y guardar: sigue en votación con los votos que tenía (sin el texto CRITERIO: 409 y se escribe a
        /// mano para aceptarla).
        /// </summary>
        public async Task RedactarAsync()
        {
            PropuestaFilaViewModel fila = _seleccionada;
            if (fila == null || _trabajando || !PuedeRedactar)
            {
                return;
            }
            Trabajando = true;
            ErrorDetalle = null;
            ResultadoAccion = null;
            try
            {
                RespuestaRedactarModel respuesta = await _servicio.Redactar(fila.Id, ensayo: false);
                await CargarAsync();
                var lineas = new List<string> { "Redactada de nuevo: sigue en votación con los votos que tenía. Revise el texto." };
                lineas.AddRange((respuesta?.Avisos ?? new List<string>()).Where(a => !string.IsNullOrWhiteSpace(a)).Select(a => a.Trim()));
                ResultadoAccion = string.Join(Environment.NewLine, lineas);
            }
            catch (AsesorApiException ex)
            {
                await FalloDetalle(ex);
            }
            finally
            {
                Trabajando = false;
            }
        }

        private async Task FalloDetalle(AsesorApiException ex)
        {
            if (ex.GestionSinTablas || ex.Estado == 403)
            {
                Fallo(ex);
                return;
            }
            ErrorDetalle = ReglasGestionAsesor.MensajeError(ex);
            if (ex.Codigo == AsesorApiException.CODIGO_PROPUESTA_DECIDIDA || ex.Codigo == AsesorApiException.CODIGO_PROPUESTA_YA_DECIDIDA_ASI)
            {
                string mensaje = ErrorDetalle;
                await CargarAsync();
                ErrorDetalle = mensaje;
            }
        }

        private void AnadirProducto()
        {
            string referencia = _nuevaReferencia?.Trim();
            if (string.IsNullOrEmpty(referencia))
            {
                return;
            }
            if (EditorProductos.All(p => !string.Equals(p.Producto, referencia, StringComparison.OrdinalIgnoreCase)))
            {
                EditorProductos.Add(new ProductoEditableViewModel(new ProductoCriterioModel { Producto = referencia, Sentido = SentidosCriterio.RECOMENDAR }));
            }
            NuevaReferencia = string.Empty;
        }

        private void NotificarAcciones()
        {
            OnPropertyChanged(nameof(HayMotivo));
            OnPropertyChanged(nameof(PuedeAceptar));
            OnPropertyChanged(nameof(PuedeRechazar));
            EnsayoAceptarCommand?.NotifyCanExecuteChanged();
            ForzarAceptarCommand?.NotifyCanExecuteChanged();
            ForzarRechazarCommand?.NotifyCanExecuteChanged();
            GuardarTextoCommand?.NotifyCanExecuteChanged();
            RedactarCommand?.NotifyCanExecuteChanged();
            ProbarCommand?.NotifyCanExecuteChanged();
            AnadirProductoCommand?.NotifyCanExecuteChanged();
        }

        #endregion

        #region Antes y después

        public bool Probando
        {
            get => _probando;
            private set
            {
                if (SetProperty(ref _probando, value))
                {
                    ProbarCommand.NotifyCanExecuteChanged();
                }
            }
        }

        public IReadOnlyList<string> Antes
        {
            get => _antes;
            private set
            {
                if (SetProperty(ref _antes, value))
                {
                    OnPropertyChanged(nameof(HayAntesYDespues));
                }
            }
        }

        public IReadOnlyList<string> Ahora
        {
            get => _ahora;
            private set => SetProperty(ref _ahora, value);
        }

        public bool HayAntesYDespues => _antes != null;

        public string TextoCambia
        {
            get => _textoCambia;
            private set => SetProperty(ref _textoCambia, value);
        }

        /// <summary>Vuelve a hacer la pregunta con el catálogo de ahora y enseña antes y después (no guarda nada).</summary>
        public async Task ProbarAsync()
        {
            PropuestaFilaViewModel fila = _seleccionada;
            if (fila == null || _probando)
            {
                return;
            }
            Probando = true;
            ErrorDetalle = null;
            try
            {
                RespuestaProbarModel prueba = await _servicio.Probar(fila.Modelo.Mensaje);
                Ahora = ReglasGestionAsesor.LineasRespuesta(prueba?.Ahora);
                Antes = ReglasGestionAsesor.LineasRespuesta(prueba?.Antes);
                TextoCambia = string.Join(Environment.NewLine, new[] { ReglasGestionAsesor.TextoCambia(prueba?.Cambia == true) }
                    .Concat((prueba?.Diferencias ?? new List<string>()).Where(d => !string.IsNullOrWhiteSpace(d)).Select(d => d.Trim())));
            }
            catch (AsesorApiException ex)
            {
                await FalloDetalle(ex);
            }
            finally
            {
                Probando = false;
            }
        }

        #endregion
    }
}
